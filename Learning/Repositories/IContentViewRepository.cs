namespace LearningBackendAPI.Repositories
{
    public interface IContentViewRepository
    {
        /// <summary>Records that the user opened the content. Opening it again keeps the first time.</summary>
        Task MarkViewedAsync(string userId, string contentType, string contentId);

        /// <summary>Which of the given content ids the user has opened.</summary>
        Task<HashSet<string>> GetViewedIdsAsync(string userId, string contentType, IEnumerable<string> contentIds);
    }
}
