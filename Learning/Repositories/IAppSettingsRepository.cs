using LearningBackendAPI.Models;

namespace LearningBackendAPI.Repositories
{
    public interface IAppSettingsRepository
    {
        Task<AppSettings?> GetAsync();
        Task SaveAsync(AppSettings settings);
    }
}
