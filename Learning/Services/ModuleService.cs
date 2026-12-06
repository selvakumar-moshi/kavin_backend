using LearningBackendAPI.DTOs;
using LearningBackendAPI.Models;
using LearningBackendAPI.Repositories;

namespace LearningBackendAPI.Services
{
    public class ModuleService : IModuleService
    {
        private const string ImageFolder = "modules";
        private const int MaxImageSizeInBytes = 5 * 1024 * 1024;
        private static readonly string[] ImageExtensions = { ".jpg", ".jpeg", ".png", ".webp" };

        private readonly IModuleRepository _repository;
        private readonly IFileStorageService _fileStorage;

        public ModuleService(IModuleRepository repository, IFileStorageService fileStorage)
        {
            _repository = repository;
            _fileStorage = fileStorage;
        }

        public Task<List<AppModule>> GetAllAsync() => _repository.GetAllAsync();

        public async Task<AppModule> GetByIdAsync(string id)
        {
            return await _repository.GetByIdAsync(id) ?? throw new KeyNotFoundException("Module not found");
        }

        public async Task<AppModule> CreateAsync(ModuleCreateRequest request)
        {
            var name = Required(request.ModuleName, "Module name", 100);
            var route = Required(request.Route, "Route", 200);
            ValidateDescription(request.Description);
            ValidatePosition(request.Position);
            ValidateImage(request.ModuleImage);

            var all = await _repository.GetAllAsync();
            EnsureRouteFree(all, route, null);

            var module = new AppModule
            {
                ModuleName = name,
                Route = route,
                Description = Clean(request.Description),
                ItemType = NormalizeItemType(request.ItemType),
                // Left out = after the last one
                Position = request.Position ?? (all.Count == 0 ? 1 : all.Max(m => m.Position) + 1)
            };
            if (HasFile(request.ModuleImage))
            {
                await UploadAsync(module, request.ModuleImage!);
            }

            try
            {
                return await _repository.CreateAsync(module);
            }
            catch
            {
                await _fileStorage.DeleteAsync(module.ModuleImageKey);
                throw;
            }
        }

        public async Task<AppModule> UpdateAsync(string id, ModuleUpdateRequest request)
        {
            var module = await GetByIdAsync(id);

            if (request.ModuleName != null)
            {
                module.ModuleName = Required(request.ModuleName, "Module name", 100);
            }
            if (request.Route != null)
            {
                var route = Required(request.Route, "Route", 200);
                EnsureRouteFree(await _repository.GetAllAsync(), route, module.Id);
                module.Route = route;
            }
            if (request.Description != null)
            {
                ValidateDescription(request.Description);
                module.Description = Clean(request.Description);
            }
            if (request.ItemType != null)
            {
                module.ItemType = NormalizeItemType(request.ItemType);
            }
            if (request.Position != null)
            {
                ValidatePosition(request.Position);
                module.Position = request.Position.Value;
            }

            string? oldKey = null;
            if (HasFile(request.ModuleImage))
            {
                ValidateImage(request.ModuleImage);
                oldKey = module.ModuleImageKey;
                await UploadAsync(module, request.ModuleImage!);
            }

            await _repository.UpdateAsync(module);
            // Only after the new image is saved, so a failed update never loses the old one
            await _fileStorage.DeleteAsync(oldKey);
            return module;
        }

        public async Task DeleteAsync(string id)
        {
            var module = await GetByIdAsync(id);
            await _repository.DeleteAsync(id);
            await _fileStorage.DeleteAsync(module.ModuleImageKey);
        }

        public static readonly string[] ItemTypes =
            { "course", "batch", "quiz", "studyMaterial", "videoMaterial", "questionPaper", "liveClass", "syllabusMaterial" };

        // Case-insensitive; empty = none. Returns the canonical spelling the app will receive.
        private static string? NormalizeItemType(string? value)
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                return null;
            }
            return ItemTypes.FirstOrDefault(t => t.Equals(value.Trim(), StringComparison.OrdinalIgnoreCase))
                ?? throw new InvalidOperationException($"ItemType must be one of: {string.Join(", ", ItemTypes)}");
        }

        private static bool HasFile(IFormFile? file) => file != null && file.Length > 0;

        private static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

        private static string Required(string? value, string label, int max)
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                throw new InvalidOperationException($"{label} is required");
            }
            value = value.Trim();
            if (value.Length > max)
            {
                throw new InvalidOperationException($"{label} must be {max} characters or fewer");
            }
            return value;
        }

        private static void ValidateDescription(string? description)
        {
            if (description != null && description.Length > 1000)
            {
                throw new InvalidOperationException("Description must be 1000 characters or fewer");
            }
        }

        private static void ValidatePosition(int? position)
        {
            if (position < 0)
            {
                throw new InvalidOperationException("Position cannot be negative");
            }
        }

        // The route is what the app navigates by, so two modules can't share it
        private static void EnsureRouteFree(List<AppModule> all, string route, string? exceptId)
        {
            if (all.Any(m => m.Id != exceptId && m.Route.Equals(route, StringComparison.OrdinalIgnoreCase)))
            {
                throw new InvalidOperationException($"Another module already uses the route \"{route}\"");
            }
        }

        private static void ValidateImage(IFormFile? file)
        {
            if (!HasFile(file))
            {
                return;
            }
            if (!ImageExtensions.Contains(Path.GetExtension(file!.FileName).ToLowerInvariant()))
            {
                throw new InvalidOperationException("Module image must be a JPG, PNG or WEBP image");
            }
            if (file.Length > MaxImageSizeInBytes)
            {
                throw new InvalidOperationException("Module image must be 5 MB or smaller");
            }
        }

        // Unique name per upload so a file never overwrites another module's image
        private async Task UploadAsync(AppModule module, IFormFile file)
        {
            var name = $"{Guid.NewGuid():N}{Path.GetExtension(file.FileName).ToLowerInvariant()}";
            try
            {
                var (url, key) = await _fileStorage.UploadImageAsync(file, ImageFolder, name);
                module.ModuleImage = url;
                module.ModuleImageKey = key;
            }
            catch (Exception ex) when (ex is Amazon.Runtime.AmazonServiceException or Amazon.Runtime.AmazonClientException)
            {
                var reason = (ex as Amazon.Runtime.AmazonServiceException)?.ErrorCode ?? "no AWS credentials or IAM role available";
                throw new InvalidOperationException($"Image upload to S3 failed: {reason}. Check the AWS credentials / IAM role and its S3 permissions (s3:PutObject) for the bucket.", ex);
            }
        }
    }
}
