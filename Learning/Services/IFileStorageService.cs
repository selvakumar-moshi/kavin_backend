namespace LearningBackendAPI.Services
{
    public interface IFileStorageService
    {
        Task<(string Url, string Key)> UploadPdfAsync(IFormFile file, string folder, string? fileName = null);
        Task<(string Url, string Key)> UploadImageAsync(IFormFile file, string folder, string? fileName = null);
        Task<(string Url, string Key)> UploadDocxAsync(IFormFile file, string folder, string? fileName = null);
        Task<(string Url, string Key)> CopyAsync(string sourceKey, string folder);
        Task DeleteAsync(string? key);
    }
}
