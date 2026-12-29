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
    /// The "(New)" badge. Lists of study materials, videos, question papers, syllabus materials, quizzes, batches and syllabus wise
    /// plans carry isNew for the student; opening one by id (GET .../{id}) marks it read. Content the app opens without that call (a PDF or video straight
    /// from the list) is marked read here.
    /// </summary>
    [ApiController]
    [Route("api/[controller]")]
    [Authorize]
    public class ContentViewController : ControllerBase
    {
        private readonly IContentViewService _contentViewService;
        private readonly ResponseHelper _responseHelper;

        public ContentViewController(IContentViewService contentViewService, ResponseHelper responseHelper)
        {
            _contentViewService = contentViewService;
            _responseHelper = responseHelper;
        }

        /// <summary>
        /// Marks one item as read for the current student: { contentType, contentId }. contentType is studyMaterial, videoMaterial,
        /// questionPaper, syllabusMaterial, quiz, bookStall, batch or syllabusPlan. Calling it again is fine. Admins have no badge, so for them it does nothing.
        /// </summary>
        [HttpPost("mark-read")]
        public async Task<IActionResult> MarkRead([FromBody] ContentViewRequest request)
        {
            try
            {
                if (User.FindFirstValue(ClaimTypes.Role) != Constants.Roles.Admin)
                {
                    await _contentViewService.MarkViewedAsync(
                        User.FindFirstValue(ClaimTypes.NameIdentifier)!, request?.ContentType ?? "", request?.ContentId ?? "");
                }
                return Ok(_responseHelper.Success<object?>(null, "Marked as read"));
            }
            catch (InvalidOperationException ex)
            {
                return BadRequest(_responseHelper.BadRequest<object>(ex.Message));
            }
            catch (KeyNotFoundException ex)
            {
                return NotFound(_responseHelper.NotFound<object>(ex.Message));
            }
        }
    }
}
