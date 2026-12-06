using LearningBackendAPI.Models;
using MongoDB.Driver;

namespace LearningBackendAPI.Repositories
{
    public class ModuleRepository : IModuleRepository
    {
        private readonly IMongoCollection<AppModule> _modules;

        public ModuleRepository(IMongoDatabase database)
        {
            _modules = database.GetCollection<AppModule>("Modules");
        }

        public async Task<List<AppModule>> GetAllAsync()
        {
            return await _modules.Find(_ => true)
                .SortBy(m => m.Position).ThenBy(m => m.ModuleName)
                .ToListAsync();
        }

        public async Task<AppModule?> GetByIdAsync(string id)
        {
            return await _modules.Find(m => m.Id == id).FirstOrDefaultAsync();
        }

        public async Task<AppModule> CreateAsync(AppModule module)
        {
            module.CreatedAt = DateTime.UtcNow;
            await _modules.InsertOneAsync(module);
            return module;
        }

        public async Task UpdateAsync(AppModule module)
        {
            module.UpdatedAt = DateTime.UtcNow;
            await _modules.ReplaceOneAsync(m => m.Id == module.Id, module);
        }

        public async Task<bool> DeleteAsync(string id)
        {
            return (await _modules.DeleteOneAsync(m => m.Id == id)).DeletedCount > 0;
        }
    }
}
