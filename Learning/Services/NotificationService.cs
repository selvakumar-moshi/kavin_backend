using LearningBackendAPI.DTOs;
using LearningBackendAPI.Models;
using LearningBackendAPI.Repositories;
using LearningBackendAPI.Utils;

namespace LearningBackendAPI.Services
{
    public class NotificationService : INotificationService
    {
        private const string AttachmentFolder = "coaching/Notification";
        private const long MaxAttachmentSizeInBytes = 10 * 1024 * 1024; // 10 MB
        private static readonly string[] AttachmentExtensions = { ".pdf", ".jpg", ".jpeg", ".png", ".webp" };

        private readonly INotificationRepository _notificationRepository;
        private readonly IFileStorageService _fileStorageService;
        private readonly IEnrollmentRepository _enrollmentRepository;
        private readonly ISyllabusWiseRepository _syllabusWiseRepository;
        private readonly ICourseRepository _courseRepository;
        private readonly IBatchRepository _batchRepository;
        private readonly IUserRepository _userRepository;
        private readonly IFolderService _folderService;
        private readonly IModuleRepository _moduleRepository;

        public NotificationService(
            INotificationRepository notificationRepository,
            IFileStorageService fileStorageService,
            IEnrollmentRepository enrollmentRepository,
            ISyllabusWiseRepository syllabusWiseRepository,
            ICourseRepository courseRepository,
            IBatchRepository batchRepository,
            IUserRepository userRepository,
            IFolderService folderService,
            IModuleRepository moduleRepository)
        {
            _moduleRepository = moduleRepository;
            _folderService = folderService;
            _userRepository = userRepository;
            _courseRepository = courseRepository;
            _batchRepository = batchRepository;
            _notificationRepository = notificationRepository;
            _fileStorageService = fileStorageService;
            _enrollmentRepository = enrollmentRepository;
            _syllabusWiseRepository = syllabusWiseRepository;
        }

        // Validates the audience and fills the notification's audience fields. A value that isn't passed keeps its current one.
        private static void ApplyAudience(Notification notification, string? audienceType, string? courseId, string? batchId, List<string>? userIds)
        {
            var type = notification.AudienceType;
            if (!string.IsNullOrWhiteSpace(audienceType))
            {
                type = Constants.NotificationAudiences.Normalize(audienceType)
                    ?? throw new InvalidOperationException("audienceType must be All, Course, Batch, Users or SyllabusPaid");
            }

            var course = string.IsNullOrWhiteSpace(courseId) ? notification.CourseId : courseId.Trim();
            var batch = string.IsNullOrWhiteSpace(batchId) ? notification.BatchId : batchId.Trim();
            var users = userIds != null
                ? userIds.Where(u => !string.IsNullOrWhiteSpace(u)).Select(u => u.Trim()).Distinct().ToList()
                : notification.UserIds;

            if (type == Constants.NotificationAudiences.Course && string.IsNullOrEmpty(course))
                throw new InvalidOperationException("courseId is required for a Course audience");
            if (type == Constants.NotificationAudiences.Batch && string.IsNullOrEmpty(batch))
                throw new InvalidOperationException("batchId is required for a Batch audience");
            if (type == Constants.NotificationAudiences.Users && (users == null || users.Count == 0))
                throw new InvalidOperationException("userIds is required for a Users audience");

            // Keep only what the chosen audience uses
            notification.AudienceType = type;
            // A Batch audience keeps the course too (Paid Flash notifications show which course the batch is in); only the batch decides who sees it.
            // A Free notification goes to everyone (All) but keeps the course / batch it was picked for, so the app can show it in that course's section.
            var freeWithCourse = type == Constants.NotificationAudiences.All && notification.CourseType == Constants.MaterialAccess.Free;
            notification.CourseId = type is Constants.NotificationAudiences.Course or Constants.NotificationAudiences.Batch || freeWithCourse ? course : null;
            notification.BatchId = type == Constants.NotificationAudiences.Batch || freeWithCourse ? batch : null;
            notification.UserIds = type == Constants.NotificationAudiences.Users ? users : null;
        }

        // Flash Notifications: turns courseType into the audience. Paid = students who bought the course (or the batch, if one is
        // given) -> Course / Batch audience; Free = everyone -> All. Returns the audience fields for ApplyAudience, so visibility and
        // the push recipients follow the existing audience logic. An explicit audienceType that contradicts courseType is rejected.
        // A syllabusId makes a Paid notification go to the students who bought that Syllabus Wise plan instead (SyllabusPaid audience).
        private async Task<(string CourseType, string AudienceType, string? CourseId, string? BatchId)> ResolveCourseTypeAsync(
            string courseType, string? audienceType, string? courseId, string? batchId, string? syllabusId = null)
        {
            var normalized = Constants.MaterialAccess.All.FirstOrDefault(a => string.Equals(a, courseType.Trim(), StringComparison.OrdinalIgnoreCase))
                ?? throw new InvalidOperationException("courseType must be Paid or Free");
            var audience = string.IsNullOrWhiteSpace(audienceType)
                ? null
                : Constants.NotificationAudiences.Normalize(audienceType)
                    ?? throw new InvalidOperationException("audienceType must be All, Course, Batch, Users or SyllabusPaid");

            if (normalized == Constants.MaterialAccess.Free)
            {
                if (audience != null && audience != Constants.NotificationAudiences.All)
                {
                    throw new InvalidOperationException("A Free notification goes to everyone - leave audienceType out or set it to All");
                }
                if (!string.IsNullOrWhiteSpace(syllabusId))
                {
                    throw new InvalidOperationException("syllabusId is only for a Paid notification - set courseType to Paid or leave syllabusId out");
                }
                // Optional course / batch: everyone still sees it; they only say which course's section it belongs to
                if (string.IsNullOrWhiteSpace(courseId))
                {
                    if (!string.IsNullOrWhiteSpace(batchId))
                    {
                        throw new InvalidOperationException("courseId is required when a batchId is given");
                    }
                    return (normalized, Constants.NotificationAudiences.All, null, null);
                }
                var (freeCourse, freeBatch) = await ValidateCourseAndBatchAsync(courseId, batchId);
                return (normalized, Constants.NotificationAudiences.All, freeCourse, freeBatch);
            }

            if (!string.IsNullOrWhiteSpace(syllabusId))
            {
                // Paid + syllabus: everyone with a verified payment for that plan
                if (!string.IsNullOrWhiteSpace(courseId) || !string.IsNullOrWhiteSpace(batchId))
                {
                    throw new InvalidOperationException("A Paid notification goes either to a syllabus (syllabusId) or to a course / batch (courseId, batchId) - send only one of them");
                }
                if (audience != null && audience != Constants.NotificationAudiences.SyllabusPaid)
                {
                    throw new InvalidOperationException("A Paid notification with a syllabusId goes to that syllabus's students - leave audienceType out or set it to SyllabusPaid");
                }
                return (normalized, Constants.NotificationAudiences.SyllabusPaid, null, null);
            }

            if (audience != null && audience != Constants.NotificationAudiences.Course && audience != Constants.NotificationAudiences.Batch)
            {
                throw new InvalidOperationException("A Paid notification goes to the students of a course or batch (courseId, batchId) or of a syllabus (syllabusId)");
            }
            if (string.IsNullOrWhiteSpace(courseId))
            {
                throw new InvalidOperationException("courseId (or syllabusId) is required for a Paid notification");
            }

            var (paidCourse, paidBatch) = await ValidateCourseAndBatchAsync(courseId, batchId);
            return (normalized, paidBatch == null ? Constants.NotificationAudiences.Course : Constants.NotificationAudiences.Batch, paidCourse, paidBatch);
        }

        // The course must exist; the batch (optional) must exist and belong to it
        private async Task<(string CourseId, string? BatchId)> ValidateCourseAndBatchAsync(string courseId, string? batchId)
        {
            var course = await _courseRepository.GetByIdAsync(courseId.Trim())
                ?? throw new InvalidOperationException(Constants.Messages.CourseNotFound);

            if (string.IsNullOrWhiteSpace(batchId))
            {
                return (course.Id, null);
            }

            var batch = await _batchRepository.GetByIdAsync(batchId.Trim())
                ?? throw new InvalidOperationException(Constants.Messages.BatchNotFound);
            if (batch.CourseId != course.Id)
            {
                throw new InvalidOperationException(Constants.Messages.BatchCourseMismatch);
            }
            return (course.Id, batch.Id);
        }

        // A Syllabus Wise plan id that must exist; empty = none
        private async Task<string?> ValidateSyllabusAsync(string? syllabusId)
        {
            if (string.IsNullOrWhiteSpace(syllabusId))
            {
                return null;
            }
            var id = syllabusId.Trim();
            if (!MongoDB.Bson.ObjectId.TryParse(id, out _) || await _syllabusWiseRepository.GetPlanByIdAsync(id) == null)
            {
                throw new InvalidOperationException("Syllabus not found");
            }
            return id;
        }

        // userIds plus the single userId; null when neither was sent (so an update keeps the saved users)
        private static List<string>? MergeUsers(List<string>? userIds, string? userId)
        {
            if (userIds == null && string.IsNullOrWhiteSpace(userId))
            {
                return null;
            }
            return (userIds ?? new List<string>()).Concat(new[] { userId ?? "" })
                .Where(u => !string.IsNullOrWhiteSpace(u)).Select(u => u.Trim()).Distinct().ToList();
        }

        private static DateTime? ToUtc(DateTime? value) => value.HasValue ? ToUtc(value.Value) : null;

        private static void EnsureValidPushWindow(DateTime? start, DateTime? end)
        {
            if (start.HasValue && end.HasValue && end.Value <= start.Value)
            {
                throw new InvalidOperationException("PushEndDate must be after PushStartDate");
            }
        }

        // Treat a time without an offset as UTC, so the stored value doesn't depend on the server's time zone
        private static DateTime ToUtc(DateTime value)
            => value.Kind == DateTimeKind.Unspecified ? DateTime.SpecifyKind(value, DateTimeKind.Utc) : value.ToUniversalTime();

        private static void QueuePush(Notification notification, DateTime? scheduledAt)
        {
            if (string.IsNullOrWhiteSpace(notification.Title) && string.IsNullOrWhiteSpace(notification.Description))
            {
                throw new InvalidOperationException("A push needs a title or a description");
            }

            var now = DateTime.UtcNow;
            var at = scheduledAt.HasValue ? ToUtc(scheduledAt.Value) : now;
            notification.SendPush = true;
            notification.PushStatus = Constants.PushStatuses.Scheduled;
            notification.PushScheduledAt = at < now ? now : at;
            notification.PushError = null;
        }

        public async Task<Notification> CreateNotificationAsync(NotificationCreateRequest request)
        {
            // Every field is optional. A type that isn't passed defaults to Flash; one that is passed must be valid.
            var type = Constants.NotificationTypes.Flash;
            if (!string.IsNullOrWhiteSpace(request.NotificationType))
            {
                type = Constants.NotificationTypes.Normalize(request.NotificationType)
                    ?? throw new InvalidOperationException(Constants.NotificationTypes.InvalidTypeMessage);
            }

            // Job Notifications use startDate / endDate; Flash Notifications use pushStartDate / pushEndDate. The other pair is ignored.
            var isJob = type == Constants.NotificationTypes.Job;
            var isAgency = type == Constants.NotificationTypes.Agency;
            EnsureValidDateRange(isJob ? request.StartDate : null, isJob ? request.EndDate : null);
            ValidateAttachment(request.File);
            FolderSelection folder = new();
            if (isAgency)
            {
                ValidateAgency(request.File);
                folder = await _folderService.ValidateAsync(request.FolderId, request.SubFolderId);
            }

            var notification = new Notification
            {
                ModuleName = CleanModuleName(request.ModuleName),
                Title = string.IsNullOrWhiteSpace(request.Title) ? null : request.Title.Trim(),
                Description = string.IsNullOrWhiteSpace(request.Description) ? null : request.Description.Trim(),
                Link = string.IsNullOrWhiteSpace(request.Link) ? null : request.Link.Trim(),
                NotificationType = type,
                FolderId = folder.FolderId,
                SubFolderId = folder.SubFolderId,
                StartDate = isJob ? request.StartDate : null,
                EndDate = isJob ? request.EndDate : null,
                PushStartDate = isJob || isAgency ? null : ToUtc(request.PushStartDate),
                PushEndDate = isJob || isAgency ? null : ToUtc(request.PushEndDate),
                CreatedAt = DateTime.UtcNow
            };
            EnsureValidPushWindow(notification.PushStartDate, notification.PushEndDate);

            if (!Constants.NotificationTypes.HasAudience(type))
            {
                // A Job or Agency Notification always goes to everyone: courseType, audienceType, courseId, batchId and users are ignored
                ApplyAudience(notification, Constants.NotificationAudiences.All, null, null, null);
            }
            else
            {
                var audienceType = request.AudienceType;
                var courseId = request.CourseId;
                var batchId = request.BatchId;
                var users = MergeUsers(request.UserIds, request.UserId);
                if (users is { Count: > 0 })
                {
                    // userIds always win: it goes to exactly those users, whatever course / batch / audience was also sent
                    (audienceType, courseId, batchId) = (Constants.NotificationAudiences.Users, null, null);
                }
                else if (!string.IsNullOrWhiteSpace(request.CourseType))
                {
                    var resolved = await ResolveCourseTypeAsync(request.CourseType, request.AudienceType, request.CourseId, request.BatchId, request.SyllabusId);
                    notification.CourseType = resolved.CourseType;
                    (audienceType, courseId, batchId) = (resolved.AudienceType, resolved.CourseId, resolved.BatchId);
                }

                ApplyAudience(notification, audienceType, courseId, batchId, users);
                // Kept with picked users too: the app still shows it in that syllabus's section
                notification.SyllabusId = await ValidateSyllabusAsync(request.SyllabusId);
            }

            if (request.SendPush == true)
            {
                QueuePush(notification, notification.PushStartDate);
            }

            if (HasFile(request.File))
            {
                await AttachAsync(notification, request.File!);
            }

            try
            {
                var created = await _notificationRepository.CreateAsync(notification);
                await AddFolderDetailsAsync(new[] { created });
                return created;
            }
            catch
            {
                // Don't leave an orphaned file behind if the notification wasn't saved
                await _fileStorageService.DeleteAsync(notification.AttachmentKey ?? "");
                throw;
            }
        }

        public async Task<Notification> UpdateNotificationAsync(string id, NotificationUpdateRequest request)
        {
            var notification = await _notificationRepository.GetByIdAsync(id);
            if (notification == null)
            {
                throw new KeyNotFoundException(Constants.Messages.NotificationNotFound);
            }

            if (notification.PushStatus == Constants.PushStatuses.Sending)
            {
                throw new InvalidOperationException("This notification's push is being sent right now - try again in a moment");
            }

            if (!string.IsNullOrWhiteSpace(request.Title))
            {
                notification.Title = request.Title.Trim();
            }

            if (!string.IsNullOrWhiteSpace(request.Description))
            {
                notification.Description = request.Description.Trim();
            }

            if (request.Link != null)
            {
                notification.Link = string.IsNullOrWhiteSpace(request.Link) ? null : request.Link.Trim();
            }

            var typeChanged = false;
            if (!string.IsNullOrWhiteSpace(request.NotificationType))
            {
                var type = Constants.NotificationTypes.Normalize(request.NotificationType);
                if (type == null)
                {
                    throw new InvalidOperationException(Constants.NotificationTypes.InvalidTypeMessage);
                }
                typeChanged = Constants.NotificationTypes.Normalize(notification.NotificationType) != type;
                notification.NotificationType = type;
            }

            // Job Notifications use startDate / endDate; Flash Notifications use pushStartDate / pushEndDate. The other pair is ignored
            // (and cleared when the notification changes type).
            if (notification.NotificationType == Constants.NotificationTypes.Agency)
            {
                // An Agency Notification has no dates
                notification.StartDate = null;
                notification.EndDate = null;
                notification.PushStartDate = null;
                notification.PushEndDate = null;
            }
            else if (notification.NotificationType == Constants.NotificationTypes.Job)
            {
                notification.PushStartDate = null;
                notification.PushEndDate = null;
                if (request.StartDate.HasValue)
                {
                    notification.StartDate = request.StartDate.Value;
                }
                if (request.EndDate.HasValue)
                {
                    notification.EndDate = request.EndDate.Value;
                }
            }
            else
            {
                if (typeChanged)
                {
                    notification.StartDate = null;
                    notification.EndDate = null;
                }
                if (request.PushStartDate.HasValue)
                {
                    notification.PushStartDate = ToUtc(request.PushStartDate);
                }
                if (request.PushEndDate.HasValue)
                {
                    notification.PushEndDate = ToUtc(request.PushEndDate);
                }
            }

            EnsureValidDateRange(notification.StartDate, notification.EndDate);
            EnsureValidPushWindow(notification.PushStartDate, notification.PushEndDate);
            ValidateAttachment(request.File);

            if (request.ModuleName != null)
            {
                // "" clears it. The module / item an older notification was linked to by id is replaced by the name.
                notification.ModuleName = CleanModuleName(request.ModuleName);
                notification.ModuleId = null;
                notification.ItemId = null;
            }

            if (notification.NotificationType == Constants.NotificationTypes.Agency)
            {
                ValidateAgency(request.File, HasFile(request.File) ? null : notification.AttachmentName);
                if (!string.IsNullOrWhiteSpace(request.FolderId) || !string.IsNullOrWhiteSpace(request.SubFolderId))
                {
                    var folder = await _folderService.ValidateAsync(
                        string.IsNullOrWhiteSpace(request.FolderId) ? notification.FolderId : request.FolderId,
                        request.SubFolderId);
                    notification.FolderId = folder.FolderId;
                    notification.SubFolderId = folder.SubFolderId;
                }
            }
            else
            {
                // Only an Agency Notification is filed under a folder
                notification.FolderId = null;
                notification.SubFolderId = null;
            }

            // A Job Notification always goes to everyone; courseType / audience / users only apply to Flash Notifications.
            var audienceType = request.AudienceType;
            var courseId = request.CourseId;
            var batchId = request.BatchId;
            var users = MergeUsers(request.UserIds, request.UserId);

            // syllabusId: sent = that ("" clears); a new course / batch or a switch to Free drops it; otherwise the saved one stays
            string? syllabusId;
            if (request.SyllabusId != null)
            {
                syllabusId = string.IsNullOrWhiteSpace(request.SyllabusId) ? null : request.SyllabusId.Trim();
            }
            else if (!string.IsNullOrWhiteSpace(request.CourseId) || !string.IsNullOrWhiteSpace(request.BatchId)
                || string.Equals(request.CourseType?.Trim(), Constants.MaterialAccess.Free, StringComparison.OrdinalIgnoreCase))
            {
                syllabusId = null;
            }
            else
            {
                syllabusId = notification.SyllabusId;
            }

            if (!Constants.NotificationTypes.HasAudience(notification.NotificationType))
            {
                notification.CourseType = null;
                syllabusId = null;
                (audienceType, courseId, batchId, users) = (Constants.NotificationAudiences.All, null, null, null);
            }
            else
            {
                // A Paid or Free notification whose course / batch / syllabus / audience is being changed is checked again
                var changingPaid = notification.CourseType != null &&
                    (!string.IsNullOrWhiteSpace(request.CourseId) || !string.IsNullOrWhiteSpace(request.BatchId) || !string.IsNullOrWhiteSpace(request.AudienceType)
                        || request.SyllabusId != null);
                if (users is { Count: > 0 })
                {
                    // userIds always win: it goes to exactly those users, whatever course / batch / audience was also sent
                    notification.CourseType = null;
                    (audienceType, courseId, batchId) = (Constants.NotificationAudiences.Users, null, null);
                }
                // Re-resolve when courseType is sent, or when a Paid notification's course / batch / audience is being changed
                else if (!string.IsNullOrWhiteSpace(request.CourseType) || changingPaid)
                {
                    var wanted = string.IsNullOrWhiteSpace(request.CourseType) ? notification.CourseType! : request.CourseType;
                    // Fall back to what is saved for the fields that weren't sent (not the saved course / batch when it now goes to a syllabus)
                    var resolved = await ResolveCourseTypeAsync(
                        wanted,
                        request.AudienceType,
                        string.IsNullOrWhiteSpace(request.CourseId) ? (syllabusId != null ? null : notification.CourseId) : request.CourseId,
                        string.IsNullOrWhiteSpace(request.BatchId) ? (syllabusId != null ? null : notification.BatchId) : request.BatchId,
                        syllabusId);
                    notification.CourseType = resolved.CourseType;
                    (audienceType, courseId, batchId) = (resolved.AudienceType, resolved.CourseId, resolved.BatchId);
                }
                else if (notification.CourseType == null && string.IsNullOrWhiteSpace(audienceType) && string.IsNullOrWhiteSpace(courseId) && string.IsNullOrWhiteSpace(batchId) && users is { Count: > 0 })
                {
                    // Only users were given: it is for exactly them
                    audienceType = Constants.NotificationAudiences.Users;
                }
            }

            ApplyAudience(notification, audienceType, courseId, batchId, users);
            // Only a changed syllabus is looked up, so a plan deleted since doesn't block editing the rest
            notification.SyllabusId = syllabusId == notification.SyllabusId ? syllabusId : await ValidateSyllabusAsync(syllabusId);

            // Push: only one that hasn't gone out can be changed here; a sent one is resent via POST {id}/push
            var pushPending = notification.PushStatus is Constants.PushStatuses.None or Constants.PushStatuses.Cancelled or Constants.PushStatuses.Scheduled;
            if (request.SendPush == true)
            {
                if (!pushPending)
                {
                    throw new InvalidOperationException("This push has already been sent - use POST /api/Notification/{id}/push to send it again");
                }
                QueuePush(notification, notification.PushStartDate);
            }
            else if (request.SendPush == false && notification.PushStatus == Constants.PushStatuses.Scheduled)
            {
                notification.SendPush = false;
                notification.PushStatus = Constants.PushStatuses.Cancelled;
            }
            else if (request.PushStartDate.HasValue && notification.PushStatus == Constants.PushStatuses.Scheduled)
            {
                // PushStartDate moved: a push still waiting goes out at the new time
                QueuePush(notification, notification.PushStartDate);
            }

            // The old file is only removed once the notification is saved with its replacement
            string? oldKey = null;
            if (HasFile(request.File))
            {
                oldKey = notification.AttachmentKey;
                await AttachAsync(notification, request.File!);
            }
            else if (request.RemoveFile == true && notification.AttachmentKey != null)
            {
                oldKey = notification.AttachmentKey;
                notification.AttachmentUrl = null;
                notification.AttachmentName = null;
                notification.AttachmentKey = null;
            }

            notification.UpdatedAt = DateTime.UtcNow;
            await _notificationRepository.UpdateAsync(id, notification);

            if (oldKey != null)
            {
                await _fileStorageService.DeleteAsync(oldKey);
            }
            await AddFolderDetailsAsync(new[] { notification });
            return notification;
        }

        private async Task<Notification> WithFolderDetailsAsync(Notification notification)
        {
            await AddFolderDetailsAsync(new[] { notification });
            return notification;
        }

        // Free text for the app (not checked against the modules); empty = none
        private static string? CleanModuleName(string? moduleName)
            => Constants.AppModules.Clean(moduleName);

        // Older notifications linked to a module by id: its name, route and item type, so the admin panel and the app don't need a
        // second call. A name the admin typed is kept as it is.
        private async Task AddModuleDetailsAsync(IEnumerable<Notification> notifications)
        {
            var linked = notifications.Where(n => n.ModuleId != null).ToList();
            if (linked.Count == 0)
            {
                return;
            }
            var modules = (await _moduleRepository.GetAllAsync()).ToDictionary(m => m.Id);
            foreach (var n in linked)
            {
                if (modules.TryGetValue(n.ModuleId!, out var module))
                {
                    n.ModuleName ??= module.ModuleName;
                    n.ModuleRoute = module.Route;
                    n.ItemType = module.ItemType;
                }
            }
        }

        private async Task AddFolderDetailsAsync(IEnumerable<Notification> notifications)
        {
            notifications = notifications.ToList();
            await AddModuleDetailsAsync(notifications);
            var filed = notifications.Where(n => n.FolderId != null).ToList();
            if (filed.Count == 0)
            {
                return;
            }

            var names = await _folderService.GetNodeNamesAsync(filed.SelectMany(n => new[] { n.FolderId, n.SubFolderId }));
            var paths = await _folderService.GetSubFolderPathsAsync(filed.Select(n => n.SubFolderId));
            var chains = await _folderService.GetSubFolderChainsAsync(filed.Select(n => n.SubFolderId));
            var folderImages = await _folderService.GetFolderImagesAsync(filed.Select(n => n.FolderId));
            foreach (var n in filed)
            {
                n.FolderImageUrl = folderImages.GetValueOrDefault(n.FolderId!);
                var chain = n.SubFolderId != null ? chains.GetValueOrDefault(n.SubFolderId) : null;
                n.SubFolderPathNodes = chain;
                n.SubFolderImageUrl = chain?.LastOrDefault()?.ImageUrl;
                n.FolderName = names.GetValueOrDefault(n.FolderId!);
                n.SubFolderName = n.SubFolderId != null ? names.GetValueOrDefault(n.SubFolderId) : null;
                n.SubFolderPath = n.SubFolderId != null ? paths.GetValueOrDefault(n.SubFolderId) : null;
            }
        }

        public async Task<bool> DeleteNotificationAsync(string id)
        {
            var notification = await _notificationRepository.GetByIdAsync(id);
            if (notification == null)
            {
                throw new KeyNotFoundException(Constants.Messages.NotificationNotFound);
            }

            var deleted = await _notificationRepository.DeleteAsync(id);
            if (deleted && notification.AttachmentKey != null)
            {
                await _fileStorageService.DeleteAsync(notification.AttachmentKey);
            }
            return deleted;
        }

        public async Task DismissForUserAsync(string id, string userId)
        {
            if (await _notificationRepository.GetByIdAsync(id) == null)
            {
                throw new KeyNotFoundException(Constants.Messages.NotificationNotFound);
            }
            await _notificationRepository.AddHiddenByAsync(id, userId);
        }

        private const int MaxMarkedAtOnce = 1000;

        public async Task MarkForUserAsync(IEnumerable<string>? ids, string userId, bool clear)
        {
            var valid = (ids ?? Enumerable.Empty<string>()).Where(id => MongoDB.Bson.ObjectId.TryParse(id, out _)).Distinct().ToList();
            if (valid.Count == 0)
            {
                throw new InvalidOperationException("ids is required: at least one notification id");
            }
            if (valid.Count > MaxMarkedAtOnce)
            {
                throw new InvalidOperationException($"At most {MaxMarkedAtOnce} notifications can be sent in one call");
            }
            await _notificationRepository.MarkForUserAsync(valid, userId, clear);
        }

        private static bool HasFile(IFormFile? file) => file != null && file.Length > 0;

        private static readonly string[] LogoExtensions = { ".jpg", ".jpeg", ".png", ".webp" };

        // Every Agency Notification field is optional; the only rule is that a logo, when there is one, is an image
        private static void ValidateAgency(IFormFile? file, string? existingLogoName = null)
        {
            var logoName = HasFile(file) ? file!.FileName : existingLogoName;
            if (!string.IsNullOrEmpty(logoName) && !LogoExtensions.Contains(Path.GetExtension(logoName).ToLowerInvariant()))
            {
                throw new InvalidOperationException("Logo must be a JPG, PNG or WEBP image");
            }
        }

        private static void ValidateAttachment(IFormFile? file)
        {
            if (!HasFile(file))
            {
                return;
            }

            var extension = Path.GetExtension(file!.FileName).ToLowerInvariant();
            if (!AttachmentExtensions.Contains(extension))
            {
                throw new InvalidOperationException("Attachment must be a PDF, or a JPG, PNG or WEBP image");
            }

            if (file.Length > MaxAttachmentSizeInBytes)
            {
                throw new InvalidOperationException("Attachment must be 10 MB or smaller");
            }
        }

        // Unique key per upload, so a file never overwrites (or is overwritten by) another notification's file
        private async Task AttachAsync(Notification notification, IFormFile file)
        {
            var originalName = Path.GetFileName(file.FileName);
            var uniqueName = $"{originalName}";
            (string Url, string Key) uploaded;
            try
            {
                uploaded = Path.GetExtension(originalName).Equals(".pdf", StringComparison.OrdinalIgnoreCase)
                    ? await _fileStorageService.UploadPdfAsync(file, AttachmentFolder, uniqueName)
                    : await _fileStorageService.UploadImageAsync(file, AttachmentFolder, uniqueName);
            }
            catch (Exception ex) when (ex is Amazon.Runtime.AmazonServiceException or Amazon.Runtime.AmazonClientException)
            {
                // Say what AWS said (e.g. AccessDenied, or no credentials / IAM role found) instead of a bare "unexpected error"
                var reason = (ex as Amazon.Runtime.AmazonServiceException)?.ErrorCode ?? "no AWS credentials or IAM role available";
                throw new InvalidOperationException($"Attachment upload to S3 failed: {reason}. Check the AWS credentials / IAM role and its S3 permissions (s3:PutObject) for the bucket.", ex);
            }
            var (url, key) = uploaded;

            notification.AttachmentUrl = url;
            notification.AttachmentName = originalName;
            notification.AttachmentKey = key;
        }

        private static readonly Dictionary<string, Func<Notification, string?>> SearchFields = new()
        {
            ["title"] = n => n.Title,
            ["description"] = n => n.Description
        };
        private static readonly string[] DefaultSearchFields = { "title", "description" };

        private static void EnsureValidDateRange(DateTime? startDate, DateTime? endDate)
        {
            if (startDate.HasValue && endDate.HasValue && endDate.Value < startDate.Value)
            {
                throw new InvalidOperationException("EndDate can't be before StartDate");
            }
        }

        public async Task<List<NotificationRecipientResponse>> GetBatchRecipientsAsync(string batchId)
        {
            if (string.IsNullOrWhiteSpace(batchId))
            {
                throw new InvalidOperationException("batchId is required");
            }
            if (await _batchRepository.GetByIdAsync(batchId.Trim()) == null)
            {
                throw new KeyNotFoundException(Constants.Messages.BatchNotFound);
            }

            // Verified students only - the same people a Batch audience (and its push) reaches
            var userIds = (await _enrollmentRepository.GetAllAsync())
                .Where(e => e.Status == Constants.EnrollmentStatuses.Verified && e.BatchId == batchId.Trim())
                .Select(e => e.UserId).Distinct().ToList();

            var recipients = new List<NotificationRecipientResponse>();
            foreach (var userId in userIds)
            {
                var user = await _userRepository.GetByIdAsync(userId);
                if (user == null) continue;
                recipients.Add(new NotificationRecipientResponse
                {
                    UserId = user.Id,
                    Name = $"{user.FirstName} {user.LastName}".Trim(),
                    ApplicationNo = user.ApplicationNo,
                    PhoneNumber = user.PhoneNumber,
                    Email = user.Email
                });
            }
            return recipients.OrderBy(r => r.Name, StringComparer.OrdinalIgnoreCase).ToList();
        }

        public async Task<Notification> QueuePushAsync(string id)
        {
            var notification = await _notificationRepository.GetByIdAsync(id)
                ?? throw new KeyNotFoundException(Constants.Messages.NotificationNotFound);
            if (string.IsNullOrWhiteSpace(notification.Title) && string.IsNullOrWhiteSpace(notification.Description))
            {
                throw new InvalidOperationException("A push needs a title or a description");
            }
            if (!await _notificationRepository.QueuePushNowAsync(id))
            {
                throw new InvalidOperationException("This notification's push is being sent right now");
            }
            return await WithFolderDetailsAsync(await _notificationRepository.GetByIdAsync(id));
        }

        public async Task<Notification> CancelPushAsync(string id)
        {
            var notification = await _notificationRepository.GetByIdAsync(id)
                ?? throw new KeyNotFoundException(Constants.Messages.NotificationNotFound);
            if (!await _notificationRepository.CancelScheduledPushAsync(id))
            {
                throw new InvalidOperationException($"Only a scheduled push can be cancelled (this one is {notification.PushStatus})");
            }
            return await WithFolderDetailsAsync(await _notificationRepository.GetByIdAsync(id));
        }

        // A student sees a notification when its audience covers them
        private async Task<List<Notification>> VisibleToAsync(List<Notification> notifications, string? userId)
        {
            if (string.IsNullOrEmpty(userId))
            {
                return notifications.Where(n => n.AudienceType == Constants.NotificationAudiences.All).ToList();
            }

            var verified = (await _enrollmentRepository.GetByUserIdAsync(userId))
                .Where(e => e.Status == Constants.EnrollmentStatuses.Verified).ToList();
            var courseIds = verified.Select(e => e.CourseId).ToHashSet();
            var batchIds = verified.Where(e => e.BatchId != null).Select(e => e.BatchId!).ToHashSet();
            var paidPlanIds = (await _syllabusWiseRepository.GetVerifiedPaymentsAsync(userId)).Select(p => p.PlanId).ToHashSet();

            // Ones the student deleted from their own list
            notifications = notifications.Where(n => n.HiddenBy == null || !n.HiddenBy.Contains(userId)).ToList();

            return notifications.Where(n => n.AudienceType switch
            {
                Constants.NotificationAudiences.Course => n.CourseId != null && courseIds.Contains(n.CourseId),
                Constants.NotificationAudiences.Batch => n.BatchId != null && batchIds.Contains(n.BatchId),
                Constants.NotificationAudiences.Users => n.UserIds != null && n.UserIds.Contains(userId),
                // One syllabus: its buyers; no syllabus: anyone who bought any syllabus
                Constants.NotificationAudiences.SyllabusPaid => n.SyllabusId != null ? paidPlanIds.Contains(n.SyllabusId) : paidPlanIds.Count > 0,
                _ => true
            }).ToList();
        }

        // The bell lists everything except a Flash Notification that was never pushed: that one only moves past on its own page. A push that
        // reached no device counts as well, so a student whose phone missed it still finds it. A type that isn't known is an old Flash.
        private static bool IsInBell(Notification n)
            => Constants.NotificationTypes.Normalize(n.NotificationType) is not (null or Constants.NotificationTypes.Flash)
                || n.PushSentAt != null
                || n.PushStatus is Constants.PushStatuses.Sending or Constants.PushStatuses.Failed;

        // Students get the content, not the admin-side targeting and delivery details
        private static void HidePushDetails(Notification n)
        {
            n.UserIds = null;
            n.SendPush = false;
            n.PushStatus = Constants.PushStatuses.None;
            n.PushScheduledAt = null;
            n.PushSentAt = null;
            n.PushTargetCount = 0;
            n.PushSuccessCount = 0;
            n.PushFailureCount = 0;
            n.PushError = null;
        }

        public async Task<PagedResult<Notification>> GetAllNotificationsAsync(string? notificationType, string? searchTerm, Dictionary<string, string>? globalFilter, int pageNumber, int pageSize, string? viewerUserId = null, bool isAdmin = true, string? syllabusId = null, string? courseId = null, string? batchId = null, bool bell = false)
        {
            var notifications = await _notificationRepository.GetAllAsync();

            // Section filters: each one sent must match
            if (!string.IsNullOrWhiteSpace(syllabusId))
            {
                notifications = notifications.Where(n => n.SyllabusId == syllabusId.Trim()).ToList();
            }
            if (!string.IsNullOrWhiteSpace(courseId))
            {
                notifications = notifications.Where(n => n.CourseId == courseId.Trim()).ToList();
            }
            if (!string.IsNullOrWhiteSpace(batchId))
            {
                notifications = notifications.Where(n => n.BatchId == batchId.Trim()).ToList();
            }

            if (!isAdmin)
            {
                notifications = await VisibleToAsync(notifications, viewerUserId);
                // Inside the PushStartDate .. PushEndDate window only (no dates = always)
                var now = DateTime.UtcNow;
                notifications = notifications
                    .Where(n => (n.PushStartDate == null || n.PushStartDate <= now) && (n.PushEndDate == null || n.PushEndDate >= now))
                    .ToList();
                if (bell)
                {
                    notifications = notifications
                        .Where(n => IsInBell(n)
                            && n.ClearedBy?.Contains(viewerUserId ?? "") != true)
                        .ToList();
                }
                notifications.ForEach(n => n.IsRead = n.ReadBy?.Contains(viewerUserId ?? "") == true);
                notifications.ForEach(HidePushDetails);
            }

            // System Notifications (one per automatic push) would flood the admin's list, so admins only get them when they ask for them
            var wantsSystem = !string.IsNullOrWhiteSpace(notificationType)
                && notificationType.Replace(" ", "").Equals("systemnotification", StringComparison.OrdinalIgnoreCase);
            if (isAdmin && !wantsSystem)
            {
                notifications = notifications.Where(n => n.NotificationType != Constants.NotificationTypes.System).ToList();
            }

            // Left out, empty or "all" = every type
            if (wantsSystem)
            {
                notifications = notifications.Where(n => n.NotificationType == Constants.NotificationTypes.System).ToList();
            }
            else if (!string.IsNullOrWhiteSpace(notificationType) && !notificationType.Trim().Equals("all", StringComparison.OrdinalIgnoreCase))
            {
                var type = Constants.NotificationTypes.Normalize(notificationType)
                    ?? throw new InvalidOperationException(Constants.NotificationTypes.InvalidTypeMessage);
                notifications = notifications.Where(n => Constants.NotificationTypes.Normalize(n.NotificationType) == type).ToList();
            }

            // Job Notifications: newest first. Every other type: oldest first, so a new one comes last.
            // In a list with several types, the job notifications are only reordered among their own positions
            notifications = notifications
                .OrderBy(n => n.CreatedAt)
                .ThenBy(n => n.Id, StringComparer.Ordinal)
                .ToList();
            static bool IsJob(Notification n) => Constants.NotificationTypes.Normalize(n.NotificationType) == Constants.NotificationTypes.Job;
            var newestJobsFirst = new Queue<Notification>(notifications.Where(IsJob).Reverse());
            notifications = notifications.Select(n => IsJob(n) ? newestJobsFirst.Dequeue() : n).ToList();
            if (bell && !isAdmin)
            {
                notifications = notifications.OrderByDescending(n => n.CreatedAt).ThenByDescending(n => n.Id, StringComparer.Ordinal).ToList();
            }

            var filtered = TextSearchHelper.ApplyFilter(notifications, searchTerm, globalFilter, SearchFields, DefaultSearchFields);
            var page = PagingHelper.ToPagedResult(filtered, pageNumber, pageSize);
            await AddFolderDetailsAsync(page.Items);
            return page;
        }
    }
}
