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

        // Admin-entered list: [{ "name": "TNPSC", "mark": 50 }, { "name": "Police", "mark": 100 }].
        // On PUT, leaving it out (or null) keeps the saved list; [] clears it
        public List<PassedCountDto>? TotalPassed { get; set; }

        // Response only - ignored when sent. bannerUrl is set with POST /api/AppSettings/banner; the counts are calculated on every GET
        public string? BannerUrl { get; set; }
        // Registered students (role User)
        public long? TotalStudents { get; set; }
        // Questions in published School Book, Current Affairs and Previous Year quizzes
        public long? TotalQuestions { get; set; }
        // Average of every student's rating (1-5, one decimal; 0 when nobody has rated yet) and how many students rated
        public double? AverageRating { get; set; }
        public long? TotalRatings { get; set; }
    }

    public class PassedCountDto
    {
        public string? Name { get; set; }
        public decimal? Mark { get; set; }
    }

    public class InfoMessagesDto
    {
        public string? Login { get; set; }
        public string? Payment { get; set; }
        public string? Batch { get; set; }
        public string? Quiz { get; set; }
    }
}
