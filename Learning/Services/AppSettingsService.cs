using System.Net.Mail;
using System.Text.RegularExpressions;
using LearningBackendAPI.DTOs;
using LearningBackendAPI.Models;
using LearningBackendAPI.Repositories;

namespace LearningBackendAPI.Services
{
    public class AppSettingsService : IAppSettingsService
    {
        private const int MaxLinkLength = 500;
        private const int MaxMessageLength = 1000;

        private readonly IAppSettingsRepository _repository;

        public AppSettingsService(IAppSettingsRepository repository)
        {
            _repository = repository;
        }

        // Before the admin has saved anything, every value comes back as an empty string
        public async Task<AppSettingsDto> GetAsync()
        {
            return ToDto(await _repository.GetAsync() ?? new AppSettings());
        }

        // First-time save. Settings are a single record, so a second create is rejected - use update instead.
        public async Task<AppSettingsDto> CreateAsync(AppSettingsDto request)
        {
            if (await _repository.GetAsync() != null)
                throw new InvalidOperationException("App settings already exist. Use PUT to update them.");

            return await SaveAsync(request);
        }

        // Replaces all settings with what the admin panel sends; a missing/null field is cleared
        public async Task<AppSettingsDto> UpdateAsync(AppSettingsDto request)
        {
            if (await _repository.GetAsync() == null)
                throw new KeyNotFoundException("App settings have not been created yet. Use POST to create them.");

            return await SaveAsync(request);
        }

        private async Task<AppSettingsDto> SaveAsync(AppSettingsDto request)
        {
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
                InfoMessages = new InfoMessages
                {
                    Login = Message(info?.Login, "infoMessages.login"),
                    Payment = Message(info?.Payment, "infoMessages.payment"),
                    Batch = Message(info?.Batch, "infoMessages.batch"),
                    Quiz = Message(info?.Quiz, "infoMessages.quiz")
                },
                UpdatedAt = DateTime.UtcNow
            };

            await _repository.SaveAsync(settings);
            return ToDto(settings);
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
        private static string Phone(string? value)
        {
            var v = Regex.Replace(value ?? "", @"[\s\-()]", "");
            if (v.Length == 0) return "";
            if (!Regex.IsMatch(v, @"^\+?\d{8,15}$"))
                throw new InvalidOperationException("whatsappNumber must be 8-15 digits, with country code (e.g. +919876543210)");
            return v;
        }

        private static string Message(string? value, string field)
        {
            var v = (value ?? "").Trim();
            if (v.Length > MaxMessageLength)
                throw new InvalidOperationException($"{field} must not exceed {MaxMessageLength} characters");
            return v;
        }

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
            InfoMessages = new InfoMessagesDto
            {
                Login = s.InfoMessages?.Login ?? "",
                Payment = s.InfoMessages?.Payment ?? "",
                Batch = s.InfoMessages?.Batch ?? "",
                Quiz = s.InfoMessages?.Quiz ?? ""
            }
        };
    }
}
