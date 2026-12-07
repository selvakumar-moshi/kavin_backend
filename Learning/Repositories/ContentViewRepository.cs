using LearningBackendAPI.Models;
using MongoDB.Driver;

namespace LearningBackendAPI.Repositories
{
    public class ContentViewRepository : IContentViewRepository
    {
        private readonly IMongoCollection<ContentView> _views;

        public ContentViewRepository(IMongoDatabase database)
        {
            _views = database.GetCollection<ContentView>("ContentViews");
            // One record per student per item, and the lookup the lists make (creating an existing index is a no-op)
            _views.Indexes.CreateOne(new CreateIndexModel<ContentView>(
                Builders<ContentView>.IndexKeys
                    .Ascending(v => v.UserId)
                    .Ascending(v => v.ContentType)
                    .Ascending(v => v.ContentId),
                new CreateIndexOptions { Unique = true }));
        }

        public async Task MarkViewedAsync(string userId, string contentType, string contentId)
        {
            // The upsert copies userId / contentType / contentId from the filter; only the time needs setting
            var update = Builders<ContentView>.Update.SetOnInsert(v => v.ViewedAt, DateTime.UtcNow);
            try
            {
                await _views.UpdateOneAsync(
                    v => v.UserId == userId && v.ContentType == contentType && v.ContentId == contentId,
                    update, new UpdateOptions { IsUpsert = true });
            }
            catch (MongoWriteException ex) when (ex.WriteError?.Category == ServerErrorCategory.DuplicateKey)
            {
                // Two opens at the same moment: the other one recorded it
            }
        }

        public async Task<HashSet<string>> GetViewedIdsAsync(string userId, string contentType, IEnumerable<string> contentIds)
        {
            var ids = contentIds.Where(id => !string.IsNullOrWhiteSpace(id)).Distinct().ToList();
            if (ids.Count == 0)
            {
                return new HashSet<string>();
            }
            var viewed = await _views
                .Find(v => v.UserId == userId && v.ContentType == contentType && ids.Contains(v.ContentId))
                .Project(v => v.ContentId)
                .ToListAsync();
            return viewed.ToHashSet();
        }
    }
}
