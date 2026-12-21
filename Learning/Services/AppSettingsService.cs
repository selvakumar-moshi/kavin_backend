using System.Net.Mail;
using System.Text.RegularExpressions;
using LearningBackendAPI.DTOs;
using LearningBackendAPI.Models;
using LearningBackendAPI.Repositories;
using LearningBackendAPI.Utils;

namespace LearningBackendAPI.Services
{
    public class AppSettingsService : IAppSettingsService
    {
        private const int MaxLinkLength = 500;
        private const string BannerFolder = "coaching/AppBanner";
        private const long MaxImageSizeInBytes = 5 * 1024 * 1024; // 5 MB
        private const int MaxBanners = 10;
        private static readonly string[] BannerExtensions = { ".jpg", ".jpeg", ".png", ".webp" };

        // Total Questions counts these modules only
        private static readonly string[] QuestionCountQuizTypes =
        {
            Constants.QuizTypes.School, Constants.QuizTypes.CurrentAffairs, Constants.QuizTypes.PreviousYear
        };

        private readonly IAppSettingsRepository _repository;
        private readonly IUserRepository _userRepository;
        private readonly IQuizRepository _quizRepository;
        private readonly IAppRatingRepository _ratingRepository;
        private readonly IFileStorageService _fileStorage;

        public AppSettingsService(IAppSettingsRepository repository, IUserRepository userRepository, IQuizRepository quizRepository,
            IAppRatingRepository ratingRepository, IFileStorageService fileStorage)
        {
            _repository = repository;
            _userRepository = userRepository;
            _quizRepository = quizRepository;
            _ratingRepository = ratingRepository;
            _fileStorage = fileStorage;
        }

        // Before the admin has saved anything, every value comes back as an empty string. The counts are always live.
        public async Task<AppSettingsDto> GetAsync()
        {
            return await WithStatsAsync(ToDto(await _repository.GetAsync() ?? new AppSettings()));
        }

        // Adds the images after the saved banners (10 at most in all). The settings must exist first.
        public async Task<AppSettingsDto> UploadBannerAsync(IEnumerable<IFormFile?> files)
        {
            var images = files.Where(f => f is { Length: > 0 }).Select(f => f!).ToList();
            if (images.Count == 0)
                throw new InvalidOperationException("Banner image is required");
            foreach (var image in images)
            {
                if (!BannerExtensions.Contains(Path.GetExtension(image.FileName).ToLowerInvariant()))
                    throw new InvalidOperationException("Banner images must be JPG, PNG or WEBP");
                if (image.Length > MaxImageSizeInBytes)
                    throw new InvalidOperationException("Banner image size must not exceed 5 MB");
            }

            var settings = await _repository.GetAsync()
                ?? throw new KeyNotFoundException("App settings have not been created yet. Use POST to create them.");
            var banners = settings.AllBanners().ToList();
            if (banners.Count + images.Count > MaxBanners)
                throw new InvalidOperationException($"You can have at most {MaxBanners} banners ({banners.Count} already added)");

            var uploaded = new List<string>();
            try
            {
                foreach (var image in images)
                {
                    // Straight under coaching/AppBanner with a unique name, so a new banner never overwrites (or serves a cached copy of) another
                    var name = Path.GetFileName(image.FileName);
                    var unique = $"{Path.GetFileNameWithoutExtension(name)}_{Guid.NewGuid().ToString("N")[..8]}{Path.GetExtension(name)}";
                    var (url, key) = await _fileStorage.UploadImageAsync(image, BannerFolder, unique);
                    uploaded.Add(key);
                    banners.Add(new AppBanner { Url = url, Key = key });
                }
                SetBanners(settings, banners);
                settings.UpdatedAt = DateTime.UtcNow;
                await _repository.SaveAsync(settings);
            }
            catch
            {
                foreach (var key in uploaded) await DeleteFileAsync(key);
                throw;
            }
            return await WithStatsAsync(ToDto(settings));
        }

        // url given: removes that banner. Left out: removes every banner
        public async Task<AppSettingsDto> RemoveBannerAsync(string? url = null)
        {
            var settings = await _repository.GetAsync()
                ?? throw new KeyNotFoundException("App settings have not been created yet. Use POST to create them.");
            var banners = settings.AllBanners().ToList();
            var removed = string.IsNullOrWhiteSpace(url)
                ? banners
                : banners.Where(b => b.Url == url.Trim()).ToList();
            if (!string.IsNullOrWhiteSpace(url) && removed.Count == 0)
                throw new KeyNotFoundException("Banner not found");

            SetBanners(settings, banners.Except(removed).ToList());
            settings.UpdatedAt = DateTime.UtcNow;
            await _repository.SaveAsync(settings);
            foreach (var banner in removed) await DeleteFileAsync(banner.Key);
            return await WithStatsAsync(ToDto(settings));
        }

        // Saves the list as "banners" and drops the old single-banner fields
        private static void SetBanners(AppSettings settings, List<AppBanner> banners)
        {
            settings.Banners = banners;
            settings.LegacyBannerUrl = null;
            settings.LegacyBannerKey = null;
        }

        // bannerUrl in a POST / PUT body: the saved banners to keep, in their new order. Null keeps them all as they are
        private static (List<AppBanner> Kept, List<AppBanner> Removed) KeepBanners(List<AppBanner> saved, List<string>? keep)
        {
            if (keep == null) return (saved, new List<AppBanner>());
            var kept = new List<AppBanner>();
            foreach (var url in keep.Select(u => (u ?? "").Trim()).Where(u => u.Length > 0).Distinct())
            {
                var banner = saved.FirstOrDefault(b => b.Url == url)
                    ?? throw new InvalidOperationException("bannerUrl can only list saved banners - upload new images with POST /api/AppSettings/banner");
                kept.Add(banner);
            }
            return (kept, saved.Except(kept).ToList());
        }

        // A file that can't be deleted from S3 must not fail the change - it is only an orphan
        private async Task DeleteFileAsync(string? key)
        {
            if (string.IsNullOrWhiteSpace(key)) return;
            try { await _fileStorage.DeleteAsync(key); } catch { }
        }

        private async Task<AppSettingsDto> WithStatsAsync(AppSettingsDto dto)
        {
            dto.TotalStudents = await _userRepository.CountByRoleAsync(Constants.Roles.User);
            dto.TotalQuestions = await _quizRepository.CountPublishedQuestionsAsync(QuestionCountQuizTypes);
            var (average, count) = await _ratingRepository.GetSummaryAsync();
            dto.AverageRating = Math.Round(average, 1);
            dto.TotalRatings = count;
            return dto;
        }

        // First-time save. Settings are a single record, so a second create is rejected - use update instead.
        public async Task<AppSettingsDto> CreateAsync(AppSettingsDto request)
        {
            if (await _repository.GetAsync() != null)
                throw new InvalidOperationException("App settings already exist. Use PUT to update them.");

            return await SaveAsync(request, null);
        }

        // Replaces all settings with what the admin panel sends; a missing/null field is cleared
        public async Task<AppSettingsDto> UpdateAsync(AppSettingsDto request)
        {
            var existing = await _repository.GetAsync()
                ?? throw new KeyNotFoundException("App settings have not been created yet. Use POST to create them.");

            return await SaveAsync(request, existing);
        }

        // New banner images have their own endpoint; bannerUrl here only keeps / reorders / removes saved ones (left out = kept).
        // totalPassed is carried over when left out
        private async Task<AppSettingsDto> SaveAsync(AppSettingsDto request, AppSettings? existing)
        {
            var (banners, removedBanners) = KeepBanners(existing?.AllBanners() ?? new List<AppBanner>(), request.BannerUrl);
            var totalPassed = request.TotalPassed == null
                ? existing?.TotalPassed ?? new List<PassedCount>()
                : PassedCounts(request.TotalPassed);

            var info = request.InfoMessages;
            var settings = new AppSettings
            {
                YoutubeLink = Link(request.YoutubeLink, "youtubeLink"),
                WhatsappChannelLink = Link(request.WhatsappChannelLink, "whatsappChannelLink"),
                InstagramLink = Link(request.InstagramLink, "instagramLink"),
                FacebookLink = Link(request.FacebookLink, "facebookLink"),
                TelegramLink = Link(request.TelegramLink, "telegramLink"),
                LearningHubLink = Link(request.LearningHubLink, "learningHubLink"),
                SupportEmail = Email(request.SupportEmail),
                WhatsappNumber = Phone(request.WhatsappNumber),
                GooglePayment = new GooglePayment
                {
                    Name = (request.GooglePayment?.Name ?? "").Trim(),
                    PhoneNumber = Phone(request.GooglePayment?.PhoneNumber, "googlePayment.phoneNumber")
                },
                InfoMessages = new InfoMessages
                {
                    Login = Message(info?.Login, "infoMessages.login"),
                    Payment = Message(info?.Payment, "infoMessages.payment"),
                    Batch = Message(info?.Batch, "infoMessages.batch"),
                    Quiz = Message(info?.Quiz, "infoMessages.quiz")
                },
                Banners = banners,
                TotalPassed = totalPassed,
                UpdatedAt = DateTime.UtcNow
            };

            await _repository.SaveAsync(settings);
            foreach (var banner in removedBanners) await DeleteFileAsync(banner.Key);
            return await WithStatsAsync(ToDto(settings));
        }

        private static string Link(string? value, string field)
        {
            var v = (value ?? "").Trim();
            if (v.Length == 0) return "";
            if (v.Length > MaxLinkLength)
                throw new InvalidOperationException($"{field} must not exceed {MaxLinkLength} characters");
            if (!Uri.TryCreate(v, UriKind.Absolute, out var uri) || (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
                throw new InvalidOperationException($"{field} must be a valid http/https URL");
            return v;
        }

        private static string Email(string? value)
        {
            var v = (value ?? "").Trim();
            if (v.Length == 0) return "";
            try
            {
                if (v.Length <= 254 && new MailAddress(v).Address == v) return v;
            }
            catch (FormatException) { }
            throw new InvalidOperationException("supportEmail must be a valid email address");
        }

        // Digits with an optional leading +; spaces, dashes and brackets are stripped. Country code expected.
        private static string Phone(string? value, string field = "whatsappNumber")
        {
            var v = Regex.Replace(value ?? "", @"[\s\-()]", "");
            if (v.Length == 0) return "";
            if (!Regex.IsMatch(v, @"^\+?\d{8,15}$"))
                throw new InvalidOperationException($"{field} must be 8-15 digits, with country code (e.g. +919876543210)");
            return v;
        }

        // Every entry needs a name (unique, case ignored) and a mark of 0 or more; the order sent is the order shown
        private static List<PassedCount> PassedCounts(List<PassedCountDto> items)
        {
            var result = new List<PassedCount>();
            var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (var i = 0; i < items.Count; i++)
            {
                var name = items[i]?.Name?.Trim();
                if (string.IsNullOrEmpty(name))
                    throw new InvalidOperationException($"totalPassed[{i}].name is required");
                if (!names.Add(name))
                    throw new InvalidOperationException($"totalPassed has \"{name}\" more than once");
                var mark = items[i].Mark
                    ?? throw new InvalidOperationException($"totalPassed[{i}].mark is required");
                if (mark < 0)
                    throw new InvalidOperationException($"totalPassed[{i}].mark must be 0 or more");
                result.Add(new PassedCount { Name = name, Mark = mark });
            }
            return result;
        }

        // No length limit: info messages can be as long as needed
        private static string Message(string? value, string field) => (value ?? "").Trim();

        private static AppSettingsDto ToDto(AppSettings s) => new()
        {
            YoutubeLink = s.YoutubeLink,
            WhatsappChannelLink = s.WhatsappChannelLink,
            InstagramLink = s.InstagramLink,
            FacebookLink = s.FacebookLink,
            TelegramLink = s.TelegramLink,
            LearningHubLink = s.LearningHubLink,
            SupportEmail = s.SupportEmail,
            WhatsappNumber = s.WhatsappNumber,
            GooglePayment = new GooglePaymentDto
            {
                Name = s.GooglePayment?.Name ?? "",
                PhoneNumber = s.GooglePayment?.PhoneNumber ?? ""
            },
            InfoMessages = new InfoMessagesDto
            {
                Login = s.InfoMessages?.Login ?? "",
                Payment = s.InfoMessages?.Payment ?? "",
                Batch = s.InfoMessages?.Batch ?? "",
                Quiz = s.InfoMessages?.Quiz ?? ""
            },
            TotalPassed = (s.TotalPassed ?? new()).Select(p => new PassedCountDto { Name = p.Name, Mark = p.Mark }).ToList(),
            BannerUrl = s.AllBanners().Select(b => b.Url).ToList()
        };
    }
}
