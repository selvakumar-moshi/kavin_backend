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
    /// App ratings from the mobile app. Each student has one rating (sending again replaces it). The overall average and count
    /// also come back in GET /api/AppSettings as averageRating and totalRatings.
    /// </summary>
    [ApiController]
    [Route("api/[controller]")]
    [Authorize(Roles = Constants.Roles.User)]
    public class AppRatingController : BusinessControllerBase
    {
        private readonly IAppRatingService _service;

        public AppRatingController(IAppRatingService service, ResponseHelper responseHelper) : base(responseHelper)
        {
            _service = service;
        }

        private string CurrentUserId => User.FindFirstValue(ClaimTypes.NameIdentifier)!;

        /// <summary>
        /// Student: rate the app - { "rating": 1-5, "comment": "optional, up to 500 characters" }. Returns the student's rating
        /// and the new overall average.
        /// </summary>
        [HttpPost]
        public Task<IActionResult> Rate([FromBody] AppRatingRequest request)
        {
            return HandleAsync(async () =>
                Ok(_responseHelper.Success(await _service.RateAsync(CurrentUserId, request), "Thank you for your rating")));
        }

        /// <summary>
        /// Student: their own rating (rating is null if they haven't rated yet) and the overall average.
        /// </summary>
        [HttpGet("me")]
        public Task<IActionResult> GetMine()
        {
            return HandleAsync(async () =>
                Ok(_responseHelper.Success(await _service.GetMineAsync(CurrentUserId), "Rating retrieved successfully")));
        }
    }
}
