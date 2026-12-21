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

        // { "name": "...", "phoneNumber": "..." }. Like the other fields, a PUT without it clears it
        public GooglePaymentDto? GooglePayment { get; set; }

        // Admin-entered list: [{ "name": "TNPSC", "mark": 50 }, { "name": "Police", "mark": 100 }].
        // On PUT, leaving it out (or null) keeps the saved list; [] clears it
        public List<PassedCountDto>? TotalPassed { get; set; }

        // The home-screen banners, in order ([] when there are none). Images are added with POST /api/AppSettings/banner.
        // On POST / PUT: leave it out (or null) to keep the saved banners; send the saved URLs to keep, in the order to show them -
        // a saved banner left out is removed ([] removes them all). Only saved URLs are accepted.
        public List<string>? BannerUrl { get; set; }

        // Response only - calculated on every GET
        // Registered students (role User)
        public long? TotalStudents { get; set; }
        // Questions in published School Book, Current Affairs and Previous Year quizzes
        public long? TotalQuestions { get; set; }
        // Average of every student's rating (1-5, one decimal; 0 when nobody has rated yet) and how many students rated
        public double? AverageRating { get; set; }
        public long? TotalRatings { get; set; }
    }

    public class GooglePaymentDto
    {
        public string? Name { get; set; }
        // Digits with an optional leading + (8-15 digits); spaces, dashes and brackets are removed
        public string? PhoneNumber { get; set; }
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
