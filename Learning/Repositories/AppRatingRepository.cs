using LearningBackendAPI.Models;
using MongoDB.Bson;
using MongoDB.Driver;

namespace LearningBackendAPI.Repositories
{
    public class AppRatingRepository : IAppRatingRepository
    {
        private readonly IMongoCollection<AppRating> _ratings;

        public AppRatingRepository(IMongoDatabase database)
        {
            _ratings = database.GetCollection<AppRating>("AppRatings");
            // One rating per student (creating an existing index is a no-op)
            _ratings.Indexes.CreateOne(new CreateIndexModel<AppRating>(
                Builders<AppRating>.IndexKeys.Ascending(r => r.UserId),
                new CreateIndexOptions { Unique = true }));
        }

        public async Task<AppRating?> GetByUserIdAsync(string userId)
        {
            return await _ratings.Find(r => r.UserId == userId).FirstOrDefaultAsync();
        }

        public async Task<AppRating> UpsertAsync(string userId, int rating, string? comment)
        {
            var now = DateTime.UtcNow;
            var update = Builders<AppRating>.Update
                .Set(r => r.Rating, rating)
                .Set(r => r.Comment, comment)
                .Set(r => r.UpdatedAt, now)
                .SetOnInsert(r => r.CreatedAt, now);
            var options = new FindOneAndUpdateOptions<AppRating> { IsUpsert = true, ReturnDocument = ReturnDocument.After };
            try
            {
                return await _ratings.FindOneAndUpdateAsync<AppRating, AppRating>(r => r.UserId == userId, update, options);
            }
            catch (MongoCommandException ex) when (ex.Code == 11000)
            {
                // Two first-time submits at once: the other one inserted, so this one updates it
                return await _ratings.FindOneAndUpdateAsync<AppRating, AppRating>(r => r.UserId == userId, update, options);
            }
        }

        public async Task<(double Average, long Count)> GetSummaryAsync()
        {
            var result = await _ratings.Aggregate()
                .Group(new BsonDocument
                {
                    { "_id", BsonNull.Value },
                    { "average", new BsonDocument("$avg", "$rating") },
                    { "count", new BsonDocument("$sum", 1) }
                })
                .FirstOrDefaultAsync();
            if (result == null) return (0, 0);
            return (result["average"].ToDouble(), result["count"].ToInt64());
        }
    }
}
