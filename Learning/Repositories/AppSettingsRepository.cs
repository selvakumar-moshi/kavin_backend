using LearningBackendAPI.Models;
using MongoDB.Driver;

namespace LearningBackendAPI.Repositories
{
    public class AppSettingsRepository : IAppSettingsRepository
    {
        private readonly IMongoCollection<AppSettings> _settings;

        public AppSettingsRepository(IMongoDatabase database)
        {
            _settings = database.GetCollection<AppSettings>("AppSettings");
        }

        public async Task<AppSettings?> GetAsync()
        {
            return await _settings.Find(s => s.Id == AppSettings.SingletonId).FirstOrDefaultAsync();
        }

        public async Task SaveAsync(AppSettings settings)
        {
            settings.Id = AppSettings.SingletonId;
            await _settings.ReplaceOneAsync(s => s.Id == AppSettings.SingletonId, settings, new ReplaceOptions { IsUpsert = true });
        }
    }
}
