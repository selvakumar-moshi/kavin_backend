using LearningBackendAPI.Models;

namespace LearningBackendAPI.Repositories
{
    public interface IModuleRepository
    {
        /// <summary>Ordered by position, then name.</summary>
        Task<List<AppModule>> GetAllAsync();
        Task<AppModule?> GetByIdAsync(string id);
        Task<AppModule> CreateAsync(AppModule module);
        Task UpdateAsync(AppModule module);
        Task<bool> DeleteAsync(string id);
    }
}
