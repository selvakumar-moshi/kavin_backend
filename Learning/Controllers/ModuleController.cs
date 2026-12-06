using LearningBackendAPI.DTOs;
using LearningBackendAPI.Helpers;
using LearningBackendAPI.Services;
using LearningBackendAPI.Utils;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace LearningBackendAPI.Controllers
{
    [ApiController]
    [Route("api/[controller]")]
    [Authorize]
    public class ModuleController : BusinessControllerBase
    {
        private readonly IModuleService _service;

        public ModuleController(IModuleService service, ResponseHelper responseHelper) : base(responseHelper)
        {
            _service = service;
        }

        /// <summary>
        /// Every module in display order (position, lowest first) - the mobile app shows them in this order.
        /// </summary>
        [HttpGet]
        public Task<IActionResult> GetAll()
        {
            return HandleAsync(async () =>
                Ok(_responseHelper.Success(await _service.GetAllAsync(), "Modules retrieved successfully")));
        }

        [HttpGet("{id}")]
        public Task<IActionResult> GetById(string id)
        {
            return HandleAsync(async () =>
                Ok(_responseHelper.Success(await _service.GetByIdAsync(id), "Module retrieved successfully")));
        }

        /// <summary>
        /// Admin: create a module (multipart/form-data; the image is the file "moduleImage").
        /// </summary>
        [HttpPost]
        [Authorize(Roles = Constants.Roles.Admin)]
        [RequestSizeLimit(6 * 1024 * 1024)]
        public Task<IActionResult> Create([FromForm] ModuleCreateRequest request)
        {
            return HandleAsync(async () =>
                Ok(_responseHelper.Success(await _service.CreateAsync(request), "Module created successfully")));
        }

        /// <summary>
        /// Admin: update a module. A field that is left out keeps its value; a file replaces the image.
        /// </summary>
        [HttpPut("{id}")]
        [Authorize(Roles = Constants.Roles.Admin)]
        [RequestSizeLimit(6 * 1024 * 1024)]
        public Task<IActionResult> Update(string id, [FromForm] ModuleUpdateRequest request)
        {
            return HandleAsync(async () =>
                Ok(_responseHelper.Success(await _service.UpdateAsync(id, request), "Module updated successfully")));
        }

        [HttpDelete("{id}")]
        [Authorize(Roles = Constants.Roles.Admin)]
        public Task<IActionResult> Delete(string id)
        {
            return HandleAsync(async () =>
            {
                await _service.DeleteAsync(id);
                return Ok(_responseHelper.Success<object>(null, "Module deleted successfully"));
            });
        }

        /// <summary>
        /// Admin: delete several modules in one call (body: { "ids": [...] }, up to 100). Each id is deleted on its own with the
        /// same rules as DELETE /{id}, so some can succeed while others fail - see "deleted" and "failed" in the response.
        /// </summary>
        [HttpPost("bulk-delete")]
        [Authorize(Roles = Constants.Roles.Admin)]
        public Task<IActionResult> BulkDelete([FromBody] BulkDeleteRequest request) =>
            this.BulkDeleteAsync(_responseHelper, request, id => _service.DeleteAsync(id), "module");
    }
}
