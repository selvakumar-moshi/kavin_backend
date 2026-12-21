using LearningBackendAPI.DTOs;

namespace LearningBackendAPI.Services
{
    public interface IAppSettingsService
    {
        Task<AppSettingsDto> GetAsync();
        Task<AppSettingsDto> CreateAsync(AppSettingsDto request);
        Task<AppSettingsDto> UpdateAsync(AppSettingsDto request);
        Task<AppSettingsDto> UploadBannerAsync(IEnumerable<IFormFile?> files);
        Task<AppSettingsDto> RemoveBannerAsync(string? url = null);
    }
}
