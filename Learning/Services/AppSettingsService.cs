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

        // Replaces the banner (the old image is removed from storage). The settings must exist first.
        public async Task<AppSettingsDto> UploadBannerAsync(IFormFile? file)
        {
            if (file == null || file.Length == 0)
                throw new InvalidOperationException("Banner image is required");
            if (file.Length > MaxImageSizeInBytes)
                throw new InvalidOperationException("Banner image size must not exceed 5 MB");

            var settings = await _repository.GetAsync()
                ?? throw new KeyNotFoundException("App settings have not been created yet. Use POST to create them.");

            // Its own folder per upload, so the new URL never serves a cached copy of the old banner
            var (url, key) = await _fileStorage.UploadImageAsync(file, $"{BannerFolder}/", Path.GetFileName(file.FileName));
            var oldKey = settings.BannerKey;
            settings.BannerUrl = url;
            settings.BannerKey = key;
            settings.UpdatedAt = DateTime.UtcNow;
            await _repository.SaveAsync(settings);
            await DeleteFileAsync(oldKey);
            return await WithStatsAsync(ToDto(settings));
        }

        public async Task<AppSettingsDto> RemoveBannerAsync()
        {
            var settings = await _repository.GetAsync()
                ?? throw new KeyNotFoundException("App settings have not been created yet. Use POST to create them.");
            var oldKey = settings.BannerKey;
            settings.BannerUrl = null;
            settings.BannerKey = null;
            settings.UpdatedAt = DateTime.UtcNow;
            await _repository.SaveAsync(settings);
            await DeleteFileAsync(oldKey);
            return await WithStatsAsync(ToDto(settings));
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

        // The banner is not part of this body (it has its own endpoint), so it is carried over; so is totalPassed when left out
        private async Task<AppSettingsDto> SaveAsync(AppSettingsDto request, AppSettings? existing)
        {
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
                BannerUrl = existing?.BannerUrl,
                BannerKey = existing?.BannerKey,
                TotalPassed = totalPassed,
                UpdatedAt = DateTime.UtcNow
            };

            await _repository.SaveAsync(settings);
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
            BannerUrl = s.BannerUrl ?? ""
        };
    }
}
