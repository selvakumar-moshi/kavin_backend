using LearningBackendAPI.Repositories;
using LearningBackendAPI.Utils;

namespace LearningBackendAPI.Services
{
    // Content saved from the admin panel that can announce itself with a push: study / video material, question paper, live class,
    // syllabus material and quiz. ModuleName is stored; the other three only fill the create / update response.
    public interface IContentPushResult
    {
        string? ModuleName { get; set; }
        bool? SendPush { get; set; }
        string? PushStatus { get; set; }
        string? PushMessage { get; set; }
    }

    // What the push is about. Course / batch content sets CourseId (and BatchId); folder content sets FolderId (and SubFolderId).
    // A quiz can have both.
    public class ContentPushTarget
    {
        public string ContentType { get; set; } = "";
        // Shown in the title: "New {Label} Added" / "{Label} Updated"
        public string Label { get; set; } = "";
        public string ContentId { get; set; } = "";
        public string Title { get; set; } = "";
        public string? ModuleName { get; set; }
        public string? CourseId { get; set; }
        public string? BatchId { get; set; }
        public string? FolderId { get; set; }
        public string? SubFolderId { get; set; }
        // Also sent to students whose Syllabus Wise purchase covers the folder (syllabus material, syllabus-wise quiz)
        public bool SyllabusWise { get; set; }
        // Free content with no course: there is no purchase to check, so every student gets it
        public bool OpenToAll { get; set; }
        public Dictionary<string, string>? Extra { get; set; }
    }

    // What each kind of content puts in its push
    public static class ContentPushTargets
    {
        public static ContentPushTarget For(Models.StudyMaterial m) => Course(Constants.ContentTypes.StudyMaterial, "Study Material",
            m.Id, m.Title, m.ModuleName, m.CourseId, m.BatchId, new() { ["fileName"] = m.PdfFileName });

        public static ContentPushTarget For(Models.VideoMaterial m) => Course(Constants.ContentTypes.VideoMaterial, "Video Material",
            m.Id, m.Title, m.ModuleName, m.CourseId, m.BatchId);

        public static ContentPushTarget For(Models.QuestionPaper m) => Course(Constants.ContentTypes.QuestionPaper, "Question Paper",
            m.Id, m.Title, m.ModuleName, m.CourseId, m.BatchId, new() { ["fileName"] = m.PdfFileName });

        // A Free live class may have no course: then every student gets it
        public static ContentPushTarget For(Models.LiveClass m)
        {
            var target = Course("liveClass", "Live Class", m.Id, m.Title, m.ModuleName, m.CourseId, m.BatchId);
            target.OpenToAll = m.LiveClassesType == Constants.MaterialAccess.Free;
            return target;
        }

        public static ContentPushTarget For(Models.SyllabusMaterial m) => new()
        {
            ContentType = Constants.ContentTypes.SyllabusMaterial,
            Label = "Syllabus Material",
            ContentId = m.Id,
            Title = m.Title,
            ModuleName = m.ModuleName,
            FolderId = m.FolderId,
            SubFolderId = m.SubFolderId,
            SyllabusWise = true,
            // syllabusType: whether the app opens it under Study Material or Video
            Extra = new() { ["fileName"] = m.PdfFileName, ["syllabusType"] = m.SyllabusType }
        };

        // Book Stall: every student can see every book, so every student gets the push
        public static ContentPushTarget For(Models.BookStallBook b) => new()
        {
            ContentType = Constants.ContentTypes.BookStall,
            Label = "Book",
            ContentId = b.Id,
            Title = b.Title,
            ModuleName = b.ModuleName,
            FolderId = b.FolderId,
            SubFolderId = b.SubFolderId,
            OpenToAll = true,
            Extra = new() { ["bookStallType"] = b.BookStallType, ["amount"] = b.Amount.ToString("0.##") }
        };

        // A quiz can have a course / batch, a folder / sub folder, or both - the path shows whichever it has
        public static ContentPushTarget For(Models.Quiz q) => new()
        {
            ContentType = Constants.ContentTypes.Quiz,
            Label = "Quiz",
            ContentId = q.Id,
            Title = q.Title,
            ModuleName = q.ModuleName,
            CourseId = q.CourseId,
            BatchId = q.BatchId,
            FolderId = q.FolderId,
            SubFolderId = q.SubFolderId,
            SyllabusWise = q.QuizType == Constants.QuizTypes.SyllabusWise,
            OpenToAll = q.QuizToView == Constants.MaterialAccess.Free,
            Extra = new() { ["quizType"] = q.QuizType ?? "" }
        };

        private static ContentPushTarget Course(string type, string label, string id, string title, string? module, string? courseId,
            string? batchId, Dictionary<string, string>? extra = null) => new()
        {
            ContentType = type,
            Label = label,
            ContentId = id,
            Title = title,
            ModuleName = module,
            CourseId = courseId,
            BatchId = batchId,
            Extra = extra
        };
    }

    public interface IContentPushService
    {
        /// <summary>Never throws: a push that can't be sent must not fail the save. Fills SendPush / PushStatus / PushMessage on the item.</summary>
        Task SendAsync(IContentPushResult item, ContentPushTarget target, bool isUpdate);

        /// <summary>Sends only when sendPush is true; otherwise the response just says no push (sendPush false, pushStatus None).</summary>
        Task SendIfRequestedAsync(IContentPushResult item, ContentPushTarget target, bool? sendPush, bool isUpdate);
    }

    public class ContentPushService : IContentPushService
    {
        // Separator between the levels of the path in the push body / notification description
        private const string Arrow = "/";

        private readonly ICourseRepository _courseRepository;
        private readonly IBatchRepository _batchRepository;
        private readonly IEnrollmentRepository _enrollmentRepository;
        private readonly ISyllabusWiseRepository _syllabusWiseRepository;
        private readonly IFolderService _folderService;
        private readonly IPushNotifier _pushNotifier;
        private readonly ILogger<ContentPushService> _logger;

        public ContentPushService(ICourseRepository courseRepository, IBatchRepository batchRepository, IEnrollmentRepository enrollmentRepository,
            ISyllabusWiseRepository syllabusWiseRepository, IFolderService folderService, IPushNotifier pushNotifier, ILogger<ContentPushService> logger)
        {
            _courseRepository = courseRepository;
            _batchRepository = batchRepository;
            _enrollmentRepository = enrollmentRepository;
            _syllabusWiseRepository = syllabusWiseRepository;
            _folderService = folderService;
            _pushNotifier = pushNotifier;
            _logger = logger;
        }

        // "" or spaces = no module name
        public static string? CleanModuleName(string? value) => Constants.AppModules.Clean(value);

        public async Task SendIfRequestedAsync(IContentPushResult item, ContentPushTarget target, bool? sendPush, bool isUpdate)
        {
            if (sendPush == true)
            {
                await SendAsync(item, target, isUpdate);
                return;
            }
            item.SendPush = false;
            item.PushStatus = Constants.PushStatuses.None;
        }

        public async Task SendAsync(IContentPushResult item, ContentPushTarget target, bool isUpdate)
        {
            item.SendPush = true;
            try
            {
                var data = new Dictionary<string, string>
                {
                    ["type"] = target.ContentType,
                    ["contentType"] = target.ContentType,
                    ["contentId"] = target.ContentId,
                    ["title"] = target.Title
                };
                var course = string.IsNullOrWhiteSpace(target.CourseId) ? null : await _courseRepository.GetByIdAsync(target.CourseId);
                // Saved without a module: the one this kind of content belongs to, so the app always knows which card it is under
                var module = target.ModuleName ?? Constants.AppModules.For(target.ContentType, target.Extra?.GetValueOrDefault("quizType"), course?.IsFree);
                var path = new List<string?> { module };
                Add(data, "moduleName", module);

                // Course / batch part of the path
                if (!string.IsNullOrWhiteSpace(target.CourseId))
                {
                    data["courseId"] = target.CourseId;
                    Add(data, "courseName", course?.CourseName);
                    path.Add(course?.CourseName);
                }
                if (!string.IsNullOrWhiteSpace(target.BatchId))
                {
                    var batch = await _batchRepository.GetByIdAsync(target.BatchId);
                    data["batchId"] = target.BatchId;
                    Add(data, "batchTitle", batch?.Title);
                    path.Add(batch?.Title);
                }

                // Folder part: the folder, then every sub folder level down to the one the item is filed in
                var folderChainIds = new HashSet<string>();
                if (!string.IsNullOrWhiteSpace(target.FolderId))
                {
                    folderChainIds.Add(target.FolderId);
                    var names = await _folderService.GetNodeNamesAsync(new[] { target.FolderId });
                    var folderName = names.GetValueOrDefault(target.FolderId);
                    data["folderId"] = target.FolderId;
                    Add(data, "folderName", folderName);
                    path.Add(folderName);
                }
                if (!string.IsNullOrWhiteSpace(target.SubFolderId))
                {
                    var chain = (await _folderService.GetSubFolderChainsAsync(new[] { target.SubFolderId }))
                        .GetValueOrDefault(target.SubFolderId) ?? new();
                    folderChainIds.UnionWith(chain.Select(n => n.Id));
                    folderChainIds.Add(target.SubFolderId);
                    data["subFolderId"] = target.SubFolderId;
                    if (chain.Count > 0)
                    {
                        data["subFolderPathIds"] = string.Join(",", chain.Select(n => n.Id));
                        data["subFolderPath"] = string.Join("/", chain.Select(n => n.Name));
                        path.AddRange(chain.Select(n => n.Name));
                    }
                }

                path.Add(target.Title);
                foreach (var (key, value) in target.Extra ?? new())
                {
                    Add(data, key, value);
                }

                var recipients = await GetRecipientsAsync(target, folderChainIds);
                if (recipients is { Count: 0 })
                {
                    item.PushStatus = Constants.PushStatuses.None;
                    item.PushMessage = !string.IsNullOrWhiteSpace(target.CourseId)
                        ? "No students have purchased this course yet, so no push was sent"
                        : "No students have purchased this syllabus yet, so no push was sent";
                    return;
                }

                var title = isUpdate ? $"{target.Label} Updated" : $"New {target.Label} Added";
                var body = string.Join(Arrow, path.Where(p => !string.IsNullOrWhiteSpace(p)));
                (item.PushStatus, item.PushMessage) = await _pushNotifier.SendAsync(recipients, title, body, data);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Push for {Type} {Id} could not be sent", target.ContentType, target.ContentId);
                item.PushStatus = Constants.PushStatuses.Failed;
                item.PushMessage = ex.Message;
            }
        }

        // null = every student (free content with no course). Otherwise the students who bought the course (verified enrollment,
        // in the batch when there is one) and/or the Syllabus Wise plan that covers the folder.
        private async Task<List<string>?> GetRecipientsAsync(ContentPushTarget target, HashSet<string> folderChainIds)
        {
            var hasCourse = !string.IsNullOrWhiteSpace(target.CourseId);
            if (!hasCourse && !target.SyllabusWise)
            {
                return target.OpenToAll ? null : new List<string>();
            }

            var ids = new HashSet<string>();
            if (hasCourse)
            {
                ids.UnionWith((await _enrollmentRepository.GetByCourseIdAsync(target.CourseId!))
                    .Where(e => e.Status == Constants.EnrollmentStatuses.Verified
                        && (string.IsNullOrWhiteSpace(target.BatchId) || e.BatchId == target.BatchId))
                    .Select(e => e.UserId));
            }
            if (target.SyllabusWise)
            {
                // Same rule as the student's access: a purchase with no folder covers everything; otherwise it covers its folder /
                // sub folder and everything below, i.e. the purchased id is somewhere on this item's folder chain
                ids.UnionWith((await _syllabusWiseRepository.GetPaymentsAsync())
                    .Where(p => p.PaymentStatus == Constants.PaymentStatuses.Verified
                        && (string.IsNullOrWhiteSpace(p.FolderId) || folderChainIds.Contains(p.FolderId)))
                    .Select(p => p.UserId));
            }
            return ids.Where(id => !string.IsNullOrWhiteSpace(id)).ToList();
        }

        private static void Add(Dictionary<string, string> data, string key, string? value)
        {
            if (!string.IsNullOrWhiteSpace(value)) data[key] = value;
        }
    }
}
