using LearningBackendAPI.Models;

namespace LearningBackendAPI.Repositories
{
    public interface IAppRatingRepository
    {
        Task<AppRating?> GetByUserIdAsync(string userId);
        // Saves the student's rating, replacing an earlier one
        Task<AppRating> UpsertAsync(string userId, int rating, string? comment);
        // Average of all ratings (0 when there are none) and how many there are
        Task<(double Average, long Count)> GetSummaryAsync();
    }
}
