using LearningBackendAPI.Models;
using LearningBackendAPI.Repositories;
using LearningBackendAPI.Utils;

namespace LearningBackendAPI.Services
{
    public interface INotificationPushService
    {
        /// <summary>Sends every push that is due, and fails any that a restart left stuck in Sending.</summary>
        Task DispatchDueAsync(CancellationToken cancellationToken);
    }

    public class NotificationPushService : INotificationPushService
    {
        private static readonly string[] ImageExtensions = { ".jpg", ".jpeg", ".png", ".webp" };

        private readonly INotificationRepository _notificationRepository;
        private readonly IDeviceTokenRepository _deviceTokenRepository;
        private readonly IEnrollmentRepository _enrollmentRepository;
        private readonly ISyllabusWiseRepository _syllabusWiseRepository;
        private readonly IPushSender _pushSender;
        private readonly IModuleRepository _moduleRepository;
        private readonly IQuizRepository _quizRepository;
        private readonly IFolderService _folderService;
        private readonly ILogger<NotificationPushService> _logger;

        public NotificationPushService(
            INotificationRepository notificationRepository,
            IDeviceTokenRepository deviceTokenRepository,
            IEnrollmentRepository enrollmentRepository,
            ISyllabusWiseRepository syllabusWiseRepository,
            IPushSender pushSender,
            ILogger<NotificationPushService> logger,
            IModuleRepository moduleRepository,
            IQuizRepository quizRepository,
            IFolderService folderService)
        {
            _moduleRepository = moduleRepository;
            _quizRepository = quizRepository;
            _folderService = folderService;
            _notificationRepository = notificationRepository;
            _deviceTokenRepository = deviceTokenRepository;
            _enrollmentRepository = enrollmentRepository;
            _syllabusWiseRepository = syllabusWiseRepository;
            _pushSender = pushSender;
            _logger = logger;
        }

        public async Task DispatchDueAsync(CancellationToken cancellationToken)
        {
            await _notificationRepository.FailStaleSendingAsync(DateTime.UtcNow.AddMinutes(-10));

            foreach (var id in await _notificationRepository.GetDuePushIdsAsync(DateTime.UtcNow))
            {
                cancellationToken.ThrowIfCancellationRequested();

                // Atomic claim: only one worker gets it, so it can't go out twice
                var notification = await _notificationRepository.ClaimForPushAsync(id, onlyIfDue: true);
                if (notification == null)
                {
                    continue;
                }

                if (notification.PushEndDate.HasValue && notification.PushEndDate.Value < DateTime.UtcNow)
                {
                    await _notificationRepository.SetPushResultAsync(id, Constants.PushStatuses.Cancelled, 0, 0, 0, "Expired (PushEndDate passed) before the push went out");
                    continue;
                }

                try
                {
                    await SendAsync(notification, cancellationToken);
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    _logger.LogError(ex, "Push for notification {Id} failed", id);
                    await _notificationRepository.SetPushResultAsync(id, Constants.PushStatuses.Failed, 0, 0, 0, ex.Message);
                }
            }
        }

        private async Task SendAsync(Notification notification, CancellationToken cancellationToken)
        {
            var tokens = (await _deviceTokenRepository.GetTokensAsync(await ResolveAudienceUserIdsAsync(notification)))
                .Distinct().ToList();
            if (tokens.Count == 0)
            {
                await _notificationRepository.SetPushResultAsync(notification.Id, Constants.PushStatuses.Failed, 0, 0, 0,
                    "No registered devices for this audience");
                return;
            }

            var data = new Dictionary<string, string>
            {
                ["notificationId"] = notification.Id,
                ["notificationType"] = notification.NotificationType
            };
            if (!string.IsNullOrWhiteSpace(notification.Link))
            {
                data["link"] = notification.Link;
            }
            // Where tapping opens: the module name the admin typed (the app routes on it)
            if (!string.IsNullOrWhiteSpace(notification.ModuleName))
            {
                data["moduleName"] = notification.ModuleName;
            }
            // What the notification was filed under, so the app can open that batch or syllabus
            if (!string.IsNullOrWhiteSpace(notification.CourseId)) data["courseId"] = notification.CourseId;
            if (!string.IsNullOrWhiteSpace(notification.BatchId)) data["batchId"] = notification.BatchId;
            if (!string.IsNullOrWhiteSpace(notification.SyllabusId)) data["syllabusId"] = notification.SyllabusId;
            // Older notifications linked by module id. A module that was deleted since is left out, so the app just opens the notification.
            if (!string.IsNullOrWhiteSpace(notification.ModuleId))
            {
                var module = await _moduleRepository.GetByIdAsync(notification.ModuleId);
                if (module != null)
                {
                    data["moduleId"] = module.Id;
                    data.TryAdd("moduleName", module.ModuleName);
                    data["moduleRoute"] = module.Route;
                    if (!string.IsNullOrWhiteSpace(notification.ItemId))
                    {
                        data["itemId"] = notification.ItemId;
                        if (!string.IsNullOrWhiteSpace(module.ItemType))
                        {
                            data["itemType"] = module.ItemType;
                        }
                        if (string.Equals(module.ItemType, "quiz", StringComparison.OrdinalIgnoreCase))
                        {
                            await AddQuizFolderAsync(data, notification.ItemId);
                        }
                    }
                }
            }
            if (!string.IsNullOrWhiteSpace(notification.AttachmentUrl))
            {
                data["attachmentUrl"] = notification.AttachmentUrl;
            }

            // Only an image attachment can be shown in the push itself; a PDF travels in the data payload above
            var imageUrl = !string.IsNullOrWhiteSpace(notification.AttachmentName)
                && ImageExtensions.Contains(Path.GetExtension(notification.AttachmentName).ToLowerInvariant())
                ? notification.AttachmentUrl
                : null;

            var result = await _pushSender.SendAsync(tokens, new PushMessage(notification.Title, notification.Description, imageUrl, data), cancellationToken);

            if (result.InvalidTokens.Count > 0)
            {
                await _deviceTokenRepository.RemoveTokensAsync(result.InvalidTokens);
            }

            var status = result.Failure == 0 ? Constants.PushStatuses.Sent
                : result.Success == 0 ? Constants.PushStatuses.Failed
                : Constants.PushStatuses.PartiallyFailed;
            await _notificationRepository.SetPushResultAsync(notification.Id, status, tokens.Count, result.Success, result.Failure, result.Error);
        }

        // A quiz item: adds where the quiz is filed, so the app can open its folder (e.g. TNPSC -> Tamil -> 7th) without another call.
        //   quizType          school, previousYear, syllabusWise ...
        //   folderId          the top folder (e.g. TNPSC)
        //   subFolderId       the quiz's own (deepest) sub folder (e.g. 7th)
        //   subFolderPathIds  every sub folder id from the first level down to subFolderId, comma separated (e.g. Tamil,7th)
        //   subFolderPath     the same levels by name, joined by "/" (e.g. "Tamil/7th")
        // A quiz that is missing (wrong itemId, or deleted) or has no folder adds nothing; a failed lookup never stops the push.
        private async Task AddQuizFolderAsync(Dictionary<string, string> data, string quizId)
        {
            try
            {
                if (!MongoDB.Bson.ObjectId.TryParse(quizId, out _))
                {
                    return;
                }
                var quiz = await _quizRepository.GetByIdAsync(quizId);
                if (quiz == null)
                {
                    _logger.LogWarning("Notification itemId {QuizId} is not a quiz; sending the push without its folder", quizId);
                    return;
                }

                if (!string.IsNullOrWhiteSpace(quiz.QuizType))
                {
                    data["quizType"] = quiz.QuizType;
                }
                if (string.IsNullOrWhiteSpace(quiz.FolderId))
                {
                    return;
                }
                data["folderId"] = quiz.FolderId;

                if (string.IsNullOrWhiteSpace(quiz.SubFolderId))
                {
                    return;
                }
                data["subFolderId"] = quiz.SubFolderId;

                var chains = await _folderService.GetSubFolderChainsAsync(new[] { quiz.SubFolderId });
                if (chains.TryGetValue(quiz.SubFolderId, out var chain) && chain.Count > 0)
                {
                    data["subFolderPathIds"] = string.Join(",", chain.Select(n => n.Id));
                }
                var paths = await _folderService.GetSubFolderPathsAsync(new[] { quiz.SubFolderId });
                if (paths.TryGetValue(quiz.SubFolderId, out var path) && !string.IsNullOrWhiteSpace(path))
                {
                    data["subFolderPath"] = path;
                }
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                _logger.LogWarning(ex, "Could not look up the folder of quiz {QuizId} for a push", quizId);
            }
        }

        // null means every device (the All audience)
        private async Task<List<string>?> ResolveAudienceUserIdsAsync(Notification notification)
        {
            switch (notification.AudienceType)
            {
                case Constants.NotificationAudiences.Users:
                    return notification.UserIds ?? new List<string>();

                case Constants.NotificationAudiences.Course:
                    return (await _enrollmentRepository.GetByCourseIdAsync(notification.CourseId ?? ""))
                        .Where(e => e.Status == Constants.EnrollmentStatuses.Verified)
                        .Select(e => e.UserId).Distinct().ToList();

                case Constants.NotificationAudiences.Batch:
                    return (await _enrollmentRepository.GetAllAsync())
                        .Where(e => e.Status == Constants.EnrollmentStatuses.Verified && e.BatchId == notification.BatchId)
                        .Select(e => e.UserId).Distinct().ToList();

                case Constants.NotificationAudiences.SyllabusPaid:
                    // One syllabus: its buyers; no syllabus: anyone who bought any syllabus
                    return (await _syllabusWiseRepository.GetPaymentsAsync())
                        .Where(p => p.PaymentStatus == Constants.PaymentStatuses.Verified
                            && (notification.SyllabusId == null || p.PlanId == notification.SyllabusId))
                        .Select(p => p.UserId).Distinct().ToList();

                default:
                    return null;
            }
        }
    }
}
