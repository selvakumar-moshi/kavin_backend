using LearningBackendAPI.DTOs;
using LearningBackendAPI.Models;

namespace LearningBackendAPI.Services
{
    public interface IModuleService
    {
        /// <summary>Every module in display order (position, lowest first).</summary>
        Task<List<AppModule>> GetAllAsync();
        Task<AppModule> GetByIdAsync(string id);
        Task<AppModule> CreateAsync(ModuleCreateRequest request);
        Task<AppModule> UpdateAsync(string id, ModuleUpdateRequest request);
        Task DeleteAsync(string id);
    }
}
