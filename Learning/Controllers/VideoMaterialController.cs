using System.Security.Claims;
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
    public class VideoMaterialController : ControllerBase
    {
        private readonly IVideoMaterialService _videoMaterialService;
        private readonly ResponseHelper _responseHelper;
        private readonly IContentViewService _contentViewService;
        private readonly IContentPushService _contentPushService;

        public VideoMaterialController(
            IVideoMaterialService videoMaterialService,
            ResponseHelper responseHelper,
            IContentViewService contentViewService,
            IContentPushService contentPushService)
        {
            _contentPushService = contentPushService;
            _contentViewService = contentViewService;
            _videoMaterialService = videoMaterialService;
            _responseHelper = responseHelper;
        }

        /// <summary>
        /// Create a new video material (Admin only)
        /// </summary>
        [HttpPost]
        [Authorize(Roles = Constants.Roles.Admin)]
        public async Task<IActionResult> CreateVideoMaterial([FromBody] VideoMaterialRequest request)
        {
            try
            {
                var result = await _videoMaterialService.CreateVideoMaterialAsync(request);
                await _contentPushService.SendIfRequestedAsync(result, ContentPushTargets.For(result), request.SendPush, isUpdate: false);
                return Ok(_responseHelper.Success(result, "Video material created successfully"));
            }
            catch (InvalidOperationException ex)
            {
                return BadRequest(_responseHelper.BadRequest<object>(ex.Message));
            }
        }

        /// <summary>
        /// Get video materials the current user has access to (Admin sees all, students see only
        /// verified/paid courses), optionally filtered via a { courseId, material, searchTerm, globalFilter,
        /// pageNumber, pageSize } body payload (courseId: filter to a single course, omit/"All" for every
        /// accessible course; material: informational tag the UI sends, e.g. "video", not used to filter since
        /// this endpoint only ever returns video materials; globalFilter: subset of title/description/batchTitle/materialToView,
        /// all four if omitted; pageNumber/pageSize default to 1/10 if omitted)
        /// </summary>
        [HttpPost("search")]
        public async Task<IActionResult> GetAllVideoMaterials([FromBody] MaterialSearchRequest? request)
        {
            var userId = User.FindFirstValue(ClaimTypes.NameIdentifier)!;
            var role = User.FindFirstValue(ClaimTypes.Role) ?? Constants.Roles.User;
            var globalFilter = request?.GlobalFilter == null
                ? new Dictionary<string, string>()
                : new Dictionary<string, string>(request.GlobalFilter);
            if (!string.IsNullOrWhiteSpace(request?.MaterialToView) &&
                !string.Equals(request.MaterialToView, "All", StringComparison.OrdinalIgnoreCase))
            {
                globalFilter["materialToView"] = request.MaterialToView;
            }
            var videoMaterials = await _videoMaterialService.GetAccessibleVideoMaterialsAsync(
                userId, role, request?.CourseId, request?.SearchTerm, globalFilter.Count > 0 ? globalFilter : null, request?.PageNumber ?? 1, request?.PageSize ?? 10);
            if (role != Constants.Roles.Admin)
            {
                // The "(New)" badge: not opened by this student yet
                await _contentViewService.ApplyIsNewAsync(userId, Constants.ContentTypes.VideoMaterial, videoMaterials.Items,
                    m => m.Id, m => m.CreatedAt, (m, isNew) => m.IsNew = isNew);
            }
            return Ok(_responseHelper.Success(videoMaterials, "Video materials retrieved successfully"));
        }

        /// <summary>
        /// Get video material by ID (only accessible if the current user's course payment is verified, or is Admin)
        /// </summary>
        [HttpGet("{id}")]
        public async Task<IActionResult> GetVideoMaterialById(string id)
        {
            try
            {
                var userId = User.FindFirstValue(ClaimTypes.NameIdentifier)!;
                var role = User.FindFirstValue(ClaimTypes.Role) ?? Constants.Roles.User;
                var videoMaterial = await _videoMaterialService.GetVideoMaterialByIdAsync(id, userId, role);
                if (role != Constants.Roles.Admin)
                {
                    // Opening it clears its "(New)" badge for this student
                    await _contentViewService.TryMarkViewedAsync(userId, Constants.ContentTypes.VideoMaterial, videoMaterial.Id);
                    videoMaterial.IsNew = false;
                }
                return Ok(_responseHelper.Success(videoMaterial, "Video material retrieved successfully"));
            }
            catch (KeyNotFoundException ex)
            {
                return NotFound(_responseHelper.NotFound<object>(ex.Message));
            }
            catch (UnauthorizedAccessException ex)
            {
                return StatusCode(StatusCodes.Status403Forbidden, _responseHelper.Forbidden<object>(ex.Message));
            }
        }

        /// <summary>
        /// Update video material (Admin only)
        /// </summary>
        [HttpPut("{id}")]
        [Authorize(Roles = Constants.Roles.Admin)]
        public async Task<IActionResult> UpdateVideoMaterial(string id, [FromBody] VideoMaterialRequest request)
        {
            try
            {
                var videoMaterial = await _videoMaterialService.UpdateVideoMaterialAsync(id, request);
                await _contentPushService.SendIfRequestedAsync(videoMaterial, ContentPushTargets.For(videoMaterial), request.SendPush, isUpdate: true);
                return Ok(_responseHelper.Success(videoMaterial, "Video material updated successfully"));
            }
            catch (KeyNotFoundException ex)
            {
                return NotFound(_responseHelper.NotFound<object>(ex.Message));
            }
            catch (InvalidOperationException ex)
            {
                return BadRequest(_responseHelper.BadRequest<object>(ex.Message));
            }
        }

        /// <summary>
        /// Delete video material (Admin only)
        /// </summary>
        [HttpDelete("{id}")]
        [Authorize(Roles = Constants.Roles.Admin)]
        public async Task<IActionResult> DeleteVideoMaterial(string id)
        {
            try
            {
                var result = await _videoMaterialService.DeleteVideoMaterialAsync(id);
                if (result)
                {
                    return Ok(_responseHelper.Success<object>(null, "Video material deleted successfully"));
                }
                return BadRequest(_responseHelper.BadRequest<object>("Failed to delete video material"));
            }
            catch (KeyNotFoundException ex)
            {
                return NotFound(_responseHelper.NotFound<object>(ex.Message));
            }
        }

        /// <summary>
        /// Admin: delete several video materials in one call (body: { "ids": [...] }, up to 100). Each id is deleted on its own with the
        /// same rules as DELETE /{id}, so some can succeed while others fail - see "deleted" and "failed" in the response.
        /// </summary>
        [HttpPost("bulk-delete")]
        [Authorize(Roles = Constants.Roles.Admin)]
        public Task<IActionResult> BulkDelete([FromBody] BulkDeleteRequest request) =>
            this.BulkDeleteAsync(_responseHelper, request, new Func<string, Task<bool>>(_videoMaterialService.DeleteVideoMaterialAsync).OrFail("video material"), "video material");
    }
}
