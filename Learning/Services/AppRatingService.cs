using LearningBackendAPI.DTOs;
using LearningBackendAPI.Models;
using LearningBackendAPI.Repositories;

namespace LearningBackendAPI.Services
{
    public interface IAppRatingService
    {
        Task<AppRatingResponse> RateAsync(string userId, AppRatingRequest? request);
        Task<AppRatingResponse> GetMineAsync(string userId);
    }

    public class AppRatingService : IAppRatingService
    {
        private const int MaxCommentLength = 500;

        private readonly IAppRatingRepository _repository;

        public AppRatingService(IAppRatingRepository repository)
        {
            _repository = repository;
        }

        // Saves the student's rating; rating again replaces the earlier one
        public async Task<AppRatingResponse> RateAsync(string userId, AppRatingRequest? request)
        {
            if (request?.Rating is not (>= 1 and <= 5))
                throw new InvalidOperationException("rating must be a whole number from 1 to 5");

            var comment = request.Comment?.Trim();
            if (string.IsNullOrEmpty(comment)) comment = null;
            if (comment?.Length > MaxCommentLength)
                throw new InvalidOperationException($"comment must not exceed {MaxCommentLength} characters");

            var saved = await _repository.UpsertAsync(userId, request.Rating.Value, comment);
            return await ToResponseAsync(saved);
        }

        public async Task<AppRatingResponse> GetMineAsync(string userId)
        {
            return await ToResponseAsync(await _repository.GetByUserIdAsync(userId));
        }

        private async Task<AppRatingResponse> ToResponseAsync(AppRating? mine)
        {
            var (average, count) = await _repository.GetSummaryAsync();
            return new AppRatingResponse
            {
                Rating = mine?.Rating,
                Comment = mine?.Comment,
                RatedAt = mine?.UpdatedAt ?? mine?.CreatedAt,
                AverageRating = Math.Round(average, 1),
                TotalRatings = count
            };
        }
    }
}
