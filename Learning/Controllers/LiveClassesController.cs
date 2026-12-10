using System.Security.Claims;
using LearningBackendAPI.DTOs;
using LearningBackendAPI.Helpers;
using LearningBackendAPI.Services;
using LearningBackendAPI.Utils;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace LearningBackendAPI.Controllers
{
    /// <summary>
    /// Scheduled live classes. Status is automatic: Not Started, then Online from startTime, then Expired at endTime.
    /// Expired classes are hidden from students and kept for the admin.
    /// </summary>
    [ApiController]
    [Route("api/[controller]")]
    [Authorize]
    public class LiveClassesController : BusinessControllerBase
    {
        private readonly ILiveClassService _service;

        private readonly IContentPushService _contentPushService;

        public LiveClassesController(ILiveClassService service, ResponseHelper responseHelper, IContentPushService contentPushService) : base(responseHelper)
        {
            _service = service;
            _contentPushService = contentPushService;
        }

        private bool IsAdmin => User.FindFirstValue(ClaimTypes.Role) == Constants.Roles.Admin;
        private string CurrentUserId => User.FindFirstValue(ClaimTypes.NameIdentifier)!;

        /// <summary>
        /// Body: { title, description?, liveClassesType ("Paid" | "Free"), courseId, batchId, date, startTime, endTime } (Admin only).
        /// Paid needs courseId and batchId and is only visible to students enrolled (verified) in that batch; Free is visible to everyone.
        /// Status starts as "Not Started".
        /// </summary>
        [HttpPost]
        [Authorize(Roles = Constants.Roles.Admin)]
        public Task<IActionResult> Create([FromBody] LiveClassRequest request) => HandleAsync(async () =>
        {
            var liveClass = await _service.CreateAsync(request);
            await _contentPushService.SendIfRequestedAsync(liveClass, ContentPushTargets.For(liveClass), request.SendPush, isUpdate: false);
            return Ok(_responseHelper.Success(liveClass, "Live class created successfully"));
        });

        /// <summary>Admin sees every live class; students don't get the Expired ones, nor Paid ones for a batch they aren't enrolled in.</summary>
        [HttpGet]
        public Task<IActionResult> GetAll() => HandleAsync(async () =>
            Ok(_responseHelper.Success(await _service.GetAllAsync(IsAdmin, CurrentUserId), "Live classes retrieved successfully")));

        [HttpGet("{id}")]
        public Task<IActionResult> GetById(string id) => HandleAsync(async () =>
            Ok(_responseHelper.Success(await _service.GetByIdAsync(id, IsAdmin, CurrentUserId), "Live class retrieved successfully")));

        /// <summary>Only the fields that are sent change (Admin only).</summary>
        [HttpPut("{id}")]
        [Authorize(Roles = Constants.Roles.Admin)]
        public Task<IActionResult> Update(string id, [FromBody] LiveClassRequest request) => HandleAsync(async () =>
        {
            var liveClass = await _service.UpdateAsync(id, request);
            await _contentPushService.SendIfRequestedAsync(liveClass, ContentPushTargets.For(liveClass), request.SendPush, isUpdate: true);
            return Ok(_responseHelper.Success(liveClass, "Live class updated successfully"));
        });

        [HttpDelete("{id}")]
        [Authorize(Roles = Constants.Roles.Admin)]
        public Task<IActionResult> Delete(string id) => HandleAsync(async () =>
        {
            await _service.DeleteAsync(id);
            return Ok(_responseHelper.Success<object?>(null, "Live class deleted successfully"));
        });

        /// <summary>
        /// Admin: delete several live classs in one call (body: { "ids": [...] }, up to 100). Each id is deleted on its own with the
        /// same rules as DELETE /{id}, so some can succeed while others fail - see "deleted" and "failed" in the response.
        /// </summary>
        [HttpPost("bulk-delete")]
        [Authorize(Roles = Constants.Roles.Admin)]
        public Task<IActionResult> BulkDelete([FromBody] BulkDeleteRequest request) =>
            this.BulkDeleteAsync(_responseHelper, request, id => _service.DeleteAsync(id), "live class");
    }
}
