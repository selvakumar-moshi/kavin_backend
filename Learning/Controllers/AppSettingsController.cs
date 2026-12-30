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
    public class AppSettingsController : BusinessControllerBase
    {
        private readonly IAppSettingsService _service;

        public AppSettingsController(IAppSettingsService service, ResponseHelper responseHelper) : base(responseHelper)
        {
            _service = service;
        }

        /// <summary>
        /// Social links, support contacts and the Info-icon messages for the mobile app. Anonymous, because
        /// the Login screen needs its info message before the user has signed in.
        /// </summary>
        [HttpGet]
        [AllowAnonymous]
        [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)] // a saved change must show at once
        public async Task<IActionResult> Get()
        {
            return Ok(_responseHelper.Success(await _service.GetAsync(), "App settings retrieved successfully"));
        }

        /// <summary>
        /// Admin: create the app settings (once). Returns 400 if they already exist - use PUT to change them.
        /// </summary>
        [HttpPost]
        [Authorize(Roles = Constants.Roles.Admin)]
        public Task<IActionResult> Create([FromBody] AppSettingsDto request)
        {
            return HandleAsync(async () =>
                Ok(_responseHelper.Success(await _service.CreateAsync(request), "App settings created successfully")));
        }

        /// <summary>
        /// Admin: update the app settings in one call. Replaces the stored settings - send every field
        /// (an omitted or null field is cleared). Returns 404 if they were never created with POST.
        /// </summary>
        [HttpPut]
        [Authorize(Roles = Constants.Roles.Admin)]
        public Task<IActionResult> Update([FromBody] AppSettingsDto request)
        {
            return HandleAsync(async () =>
                Ok(_responseHelper.Success(await _service.UpdateAsync(request), "App settings updated successfully")));
        }

        /// <summary>
        /// Admin: add home-screen banners (multipart/form-data: "image" and / or repeated "images" - JPG, PNG or WEBP, max 5 MB each).
        /// They are added after the saved ones, 10 banners at most in all; the response's bannerUrl is the list the mobile app shows.
        /// Returns 404 if the settings were never created.
        /// </summary>
        [HttpPost("banner")]
        [Authorize(Roles = Constants.Roles.Admin)]
        [Consumes("multipart/form-data")]
        [RequestSizeLimit(60 * 1024 * 1024)]
        [RequestFormLimits(MultipartBodyLengthLimit = 60 * 1024 * 1024)]
        public Task<IActionResult> UploadBanner([FromForm] AppBannerRequest request)
        {
            var files = new List<IFormFile?> { request?.Image };
            files.AddRange(request?.Images ?? new List<IFormFile>());
            return HandleAsync(async () =>
                Ok(_responseHelper.Success(await _service.UploadBannerAsync(files), "Banner uploaded successfully")));
        }

        /// <summary>
        /// Admin: remove a banner - ?url= one of the bannerUrl values. Without url, every banner is removed.
        /// </summary>
        [HttpDelete("banner")]
        [Authorize(Roles = Constants.Roles.Admin)]
        public Task<IActionResult> RemoveBanner([FromQuery] string? url)
        {
            return HandleAsync(async () =>
                Ok(_responseHelper.Success(await _service.RemoveBannerAsync(url), "Banner removed successfully")));
        }
    }
}
