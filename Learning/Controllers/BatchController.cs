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
    public class BatchController : ControllerBase
    {
        private readonly IBatchService _batchService;
        private readonly IContentViewService _contentViewService;
        private readonly ResponseHelper _responseHelper;

        public BatchController(
            IBatchService batchService,
            IContentViewService contentViewService,
            ResponseHelper responseHelper)
        {
            _batchService = batchService;
            _contentViewService = contentViewService;
            _responseHelper = responseHelper;
        }

        /// <summary>
        /// Create a new batch mapped to a course (Admin only). Form data: title, courseId, batchFrom, batchTo, expireAt?, description?,
        /// sendPush? (true pushes "new batch available" to every student), whatsAppLink?, telegramLink?, file? (optional PDF, max 10 MB, returned as pdfUrl / pdfName).
        /// </summary>
        [HttpPost]
        [Authorize(Roles = Constants.Roles.Admin)]
        [Consumes("multipart/form-data")]
        [RequestSizeLimit(12 * 1024 * 1024)]
        public async Task<IActionResult> CreateBatch([FromForm] BatchCreateRequest request)
        {
            try
            {
                var batch = await _batchService.CreateBatchAsync(request);
                return Ok(_responseHelper.Success(batch, "Batch created successfully"));
            }
            catch (InvalidOperationException ex)
            {
                return BadRequest(_responseHelper.BadRequest<object>(ex.Message));
            }
        }

        /// <summary>
        /// Update a batch (Admin only). Form data like create, only what is sent changes: a new file replaces the PDF,
        /// removeFile=true deletes it.
        /// sendPush=true pushes the students enrolled in the batch; the response shows sendPush, pushStatus and pushMessage.
        /// </summary>
        [HttpPut("{id}")]
        [Authorize(Roles = Constants.Roles.Admin)]
        [Consumes("multipart/form-data")]
        [RequestSizeLimit(12 * 1024 * 1024)]
        public async Task<IActionResult> UpdateBatch(string id, [FromForm] BatchUpdateRequest request)
        {
            try
            {
                var batch = await _batchService.UpdateBatchAsync(id, request);
                return Ok(_responseHelper.Success(batch, "Batch updated successfully"));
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
        /// Get batches, optionally filtered via a { courseId, searchTerm, globalFilter, pageNumber, pageSize }
        /// body payload (globalFilter: subset of title/courseName). Admin (authenticated) sees all
        /// batches including past ones; everyone else (including anonymous callers during registration)
        /// only sees current/future, non-expired batches, and gets whatsAppLink / telegramLink only for a batch
        /// they hold a verified enrollment in. A signed-in student also gets isNew on each batch. pageNumber/pageSize default to 1/10 if omitted.
        /// </summary>
        [HttpPost("search")]
        [AllowAnonymous]
        public async Task<IActionResult> GetBatches([FromBody] BatchSearchRequest? request)
        {
            var isAdmin = User.FindFirstValue(ClaimTypes.Role) == Constants.Roles.Admin;
            var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
            var batches = await _batchService.GetBatchesAsync(
                request?.CourseId, includeExpired: isAdmin, request?.SearchTerm, request?.GlobalFilter,
                request?.PageNumber ?? 1, request?.PageSize ?? 10, userId);
            if (!isAdmin && !string.IsNullOrWhiteSpace(userId))
            {
                await _contentViewService.ApplyIsNewAsync(userId, Constants.ContentTypes.Batch, batches.Items,
                    b => b.Id, b => b.CreatedAt, (b, isNew) => b.IsNew = isNew);
            }
            return Ok(_responseHelper.Success(batches, "Batches retrieved successfully"));
        }

        /// <summary>
        /// Delete a batch (Admin only)
        /// </summary>
        [HttpDelete("{id}")]
        [Authorize(Roles = Constants.Roles.Admin)]
        public async Task<IActionResult> DeleteBatch(string id)
        {
            try
            {
                var result = await _batchService.DeleteBatchAsync(id);
                if (result)
                {
                    return Ok(_responseHelper.Success<object>(null, "Batch deleted successfully"));
                }
                return BadRequest(_responseHelper.BadRequest<object>("Failed to delete batch"));
            }
            catch (KeyNotFoundException ex)
            {
                return NotFound(_responseHelper.NotFound<object>(ex.Message));
            }
        }

        /// <summary>
        /// Admin: delete several batchs in one call (body: { "ids": [...] }, up to 100). Each id is deleted on its own with the
        /// same rules as DELETE /{id}, so some can succeed while others fail - see "deleted" and "failed" in the response.
        /// </summary>
        [HttpPost("bulk-delete")]
        [Authorize(Roles = Constants.Roles.Admin)]
        public Task<IActionResult> BulkDelete([FromBody] BulkDeleteRequest request) =>
            this.BulkDeleteAsync(_responseHelper, request, new Func<string, Task<bool>>(_batchService.DeleteBatchAsync).OrFail("batch"), "batch");
    }
}
