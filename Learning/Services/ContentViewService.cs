using LearningBackendAPI.Repositories;
using LearningBackendAPI.Utils;

namespace LearningBackendAPI.Services
{
    // The "(New)" badge on study materials, videos, question papers, syllabus materials, quizzes, books, batches and syllabus wise plans. Each student has their own
    // read state: an item is New for a student until that student opens it, whoever else has opened it.
    public interface IContentViewService
    {
        /// <summary>Records that the student opened the content, so it is no longer New for them. Unknown type or item: an error.</summary>
        Task MarkViewedAsync(string userId, string contentType, string contentId);

        /// <summary>Marks it viewed and never throws: opening the content must not fail because the badge couldn't be cleared.</summary>
        Task TryMarkViewedAsync(string userId, string contentType, string contentId);

        /// <summary>Sets IsNew on each item for this student: not opened yet, and added within the "new" window.</summary>
        Task ApplyIsNewAsync<T>(string userId, string contentType, IEnumerable<T> items,
            Func<T, string> idOf, Func<T, DateTime> addedAtOf, Action<T, bool> setIsNew);
    }

    public class ContentViewService : IContentViewService
    {
        // Content older than this is never New, so the badge doesn't light up every old item (e.g. right after this feature goes
        // live, or for a student who just joined). Config NewContent:WindowDays; 0 or less = no limit.
        private const int DefaultWindowDays = 30;

        private readonly IContentViewRepository _repository;
        private readonly IStudyMaterialRepository _studyMaterialRepository;
        private readonly IVideoMaterialRepository _videoMaterialRepository;
        private readonly IQuestionPaperRepository _questionPaperRepository;
        private readonly ISyllabusMaterialRepository _syllabusMaterialRepository;
        private readonly IQuizRepository _quizRepository;
        private readonly IBookStallRepository _bookStallRepository;
        private readonly IBatchRepository _batchRepository;
        private readonly ISyllabusWiseRepository _syllabusWiseRepository;
        private readonly ILogger<ContentViewService> _logger;
        private readonly int _windowDays;

        public ContentViewService(
            IContentViewRepository repository,
            IStudyMaterialRepository studyMaterialRepository,
            IVideoMaterialRepository videoMaterialRepository,
            IQuestionPaperRepository questionPaperRepository,
            ISyllabusMaterialRepository syllabusMaterialRepository,
            IQuizRepository quizRepository,
            IBookStallRepository bookStallRepository,
            IBatchRepository batchRepository,
            ISyllabusWiseRepository syllabusWiseRepository,
            IConfiguration configuration,
            ILogger<ContentViewService> logger)
        {
            _repository = repository;
            _studyMaterialRepository = studyMaterialRepository;
            _videoMaterialRepository = videoMaterialRepository;
            _questionPaperRepository = questionPaperRepository;
            _syllabusMaterialRepository = syllabusMaterialRepository;
            _quizRepository = quizRepository;
            _bookStallRepository = bookStallRepository;
            _batchRepository = batchRepository;
            _syllabusWiseRepository = syllabusWiseRepository;
            _logger = logger;
            _windowDays = configuration.GetValue("NewContent:WindowDays", DefaultWindowDays);
        }

        public async Task MarkViewedAsync(string userId, string contentType, string contentId)
        {
            var type = Constants.ContentTypes.Normalize(contentType)
                ?? throw new InvalidOperationException($"contentType must be one of: {string.Join(", ", Constants.ContentTypes.All)}");
            var id = contentId?.Trim() ?? "";
            if (!MongoDB.Bson.ObjectId.TryParse(id, out _) || !await ExistsAsync(type, id))
            {
                throw new KeyNotFoundException($"No {type} with id \"{id}\"");
            }
            await _repository.MarkViewedAsync(userId, type, id);
        }

        public async Task TryMarkViewedAsync(string userId, string contentType, string contentId)
        {
            try
            {
                await _repository.MarkViewedAsync(userId, contentType, contentId);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Could not mark {ContentType} {ContentId} as viewed for user {UserId}", contentType, contentId, userId);
            }
        }

        public async Task ApplyIsNewAsync<T>(string userId, string contentType, IEnumerable<T> items,
            Func<T, string> idOf, Func<T, DateTime> addedAtOf, Action<T, bool> setIsNew)
        {
            var list = items.ToList();
            if (list.Count == 0)
            {
                return;
            }

            var since = _windowDays > 0 ? DateTime.UtcNow.AddDays(-_windowDays) : DateTime.MinValue;
            var recent = list.Where(i => addedAtOf(i) >= since).ToList();
            var viewed = await _repository.GetViewedIdsAsync(userId, contentType, recent.Select(idOf));
            foreach (var item in list)
            {
                setIsNew(item, addedAtOf(item) >= since && !viewed.Contains(idOf(item)));
            }
        }

        private async Task<bool> ExistsAsync(string type, string id) => type switch
        {
            Constants.ContentTypes.StudyMaterial => await _studyMaterialRepository.GetByIdAsync(id) != null,
            Constants.ContentTypes.VideoMaterial => await _videoMaterialRepository.GetByIdAsync(id) != null,
            Constants.ContentTypes.QuestionPaper => await _questionPaperRepository.GetByIdAsync(id) != null,
            Constants.ContentTypes.SyllabusMaterial => await _syllabusMaterialRepository.GetByIdAsync(id) != null,
            Constants.ContentTypes.Quiz => await _quizRepository.GetByIdAsync(id) != null,
            Constants.ContentTypes.BookStall => await _bookStallRepository.GetBookByIdAsync(id) != null,
            Constants.ContentTypes.Batch => await _batchRepository.GetByIdAsync(id) != null,
            Constants.ContentTypes.SyllabusPlan => await _syllabusWiseRepository.GetPlanByIdAsync(id) != null,
            _ => false
        };
    }
}
