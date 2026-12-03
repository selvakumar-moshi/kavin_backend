using LearningBackendAPI.DTOs;

namespace LearningBackendAPI.Services
{
    public interface IAppSettingsService
    {
        Task<AppSettingsDto> GetAsync();
        Task<AppSettingsDto> CreateAsync(AppSettingsDto request);
        Task<AppSettingsDto> UpdateAsync(AppSettingsDto request);
    }
}
