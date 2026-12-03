namespace LearningBackendAPI.DTOs
{
    // Request and response body for /api/AppSettings
    public class AppSettingsDto
    {
        public string? YoutubeLink { get; set; }
        public string? WhatsappChannelLink { get; set; }
        public string? InstagramLink { get; set; }
        public string? FacebookLink { get; set; }
        public string? TelegramLink { get; set; }
        public string? LearningHubLink { get; set; }
        public string? SupportEmail { get; set; }
        public string? WhatsappNumber { get; set; }
        public InfoMessagesDto? InfoMessages { get; set; }
    }

    public class InfoMessagesDto
    {
        public string? Login { get; set; }
        public string? Payment { get; set; }
        public string? Batch { get; set; }
        public string? Quiz { get; set; }
    }
}
