using LearningBackendAPI.Models;
using LearningBackendAPI.Repositories;
using LearningBackendAPI.Utils;

namespace LearningBackendAPI.Services
{
    // Sends a push to some students' devices (payment status, new course / batch) and keeps a "System Notification" record of it,
    // so the app can list it in the bell and the student can delete it. The record is a Notification (audience All, or Users for
    // the students it was sent to); a student deleting it only hides it for themselves.
    public interface IPushNotifier
    {
        /// <summary>userIds null = every registered device. Never throws: a push that can't be sent must not fail the action that triggered it.</summary>
        /// <returns>Status: Sent, PartiallyFailed or Failed (see Constants.PushStatuses), and a short reason when it isn't Sent.</returns>
        Task<(string Status, string? Message)> SendAsync(IEnumerable<string>? userIds, string title, string body, Dictionary<string, string>? data = null);
    }

    public class PushNotifier : IPushNotifier
    {
        private readonly IDeviceTokenRepository _deviceTokenRepository;
        private readonly INotificationRepository _notificationRepository;
        private readonly IPushSender _pushSender;
        private readonly ILogger<PushNotifier> _logger;

        public PushNotifier(IDeviceTokenRepository deviceTokenRepository, INotificationRepository notificationRepository, IPushSender pushSender, ILogger<PushNotifier> logger)
        {
            _deviceTokenRepository = deviceTokenRepository;
            _notificationRepository = notificationRepository;
            _pushSender = pushSender;
            _logger = logger;
        }

        public async Task<(string Status, string? Message)> SendAsync(IEnumerable<string>? userIds, string title, string body, Dictionary<string, string>? data = null)
        {
            string? notificationId = null;
            try
            {
                var ids = userIds?.Distinct().ToList();
                if (ids is { Count: 0 })
                {
                    return (Constants.PushStatuses.Failed, "No recipients");
                }

                // Saved first, even if the push can't be delivered, so the student still sees it in the app
                notificationId = await SaveRecordAsync(ids, title, body, data);

                var tokens = (await _deviceTokenRepository.GetTokensAsync(ids)).Distinct().ToList();
                if (tokens.Count == 0)
                {
                    const string noDevice = "The student has no registered device";
                    await SetResultAsync(notificationId, Constants.PushStatuses.Failed, 0, 0, 0, noDevice);
                    return (Constants.PushStatuses.Failed, noDevice);
                }

                // Every system push says what it is, so the app doesn't file it under a default type (e.g. Flash)
                var payload = new Dictionary<string, string>(data ?? new Dictionary<string, string>())
                {
                    ["notificationType"] = Constants.NotificationTypes.System
                };
                if (notificationId != null)
                {
                    payload["notificationId"] = notificationId;
                }

                var result = await _pushSender.SendAsync(tokens, new PushMessage(title, body, null, payload));
                if (result.InvalidTokens.Count > 0)
                {
                    await _deviceTokenRepository.RemoveTokensAsync(result.InvalidTokens);
                }
                if (result.Failure > 0)
                {
                    _logger.LogWarning("Push \"{Title}\": {Success} sent, {Failure} failed ({Error})", title, result.Success, result.Failure, result.Error);
                }

                var outcome = result.Failure == 0 ? (Constants.PushStatuses.Sent, (string?)null)
                    : result.Success == 0 ? (Constants.PushStatuses.Failed, result.Error ?? "The push could not be delivered")
                    : (Constants.PushStatuses.PartiallyFailed, result.Error);
                await SetResultAsync(notificationId, outcome.Item1, tokens.Count, result.Success, result.Failure, outcome.Item2);
                return outcome;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Push \"{Title}\" could not be sent", title);
                await SetResultAsync(notificationId, Constants.PushStatuses.Failed, 0, 0, 0, ex.Message);
                return (Constants.PushStatuses.Failed, ex.Message);
            }
        }

        // Never throws: not being able to keep the record must not stop the push
        private async Task<string?> SaveRecordAsync(List<string>? userIds, string title, string body, Dictionary<string, string>? data)
        {
            try
            {
                var record = await _notificationRepository.CreateAsync(new Notification
                {
                    Title = title,
                    Description = body,
                    NotificationType = Constants.NotificationTypes.System,
                    AudienceType = userIds == null ? Constants.NotificationAudiences.All : Constants.NotificationAudiences.Users,
                    UserIds = userIds,
                    SendPush = true,
                    Data = data == null ? null : new Dictionary<string, string>(data)
                });
                return record.Id;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "The record of push \"{Title}\" could not be saved", title);
                return null;
            }
        }

        private async Task SetResultAsync(string? notificationId, string status, int target, int success, int failure, string? error)
        {
            if (notificationId == null)
            {
                return;
            }
            try
            {
                await _notificationRepository.SetPushResultAsync(notificationId, status, target, success, failure, error);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "The result of push {Id} could not be saved", notificationId);
            }
        }
    }
}
