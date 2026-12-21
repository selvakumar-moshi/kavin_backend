using MongoDB.Bson.Serialization.Attributes;

namespace LearningBackendAPI.Models
{
    // App-wide settings managed from the admin panel. A single document (fixed _id) in the AppSettings collection.
    [BsonIgnoreExtraElements]
    public class AppSettings
    {
        public const string SingletonId = "app";

        [BsonId]
        public string Id { get; set; } = SingletonId;

        [BsonElement("youtubeLink")]
        public string YoutubeLink { get; set; } = "";

        [BsonElement("whatsappChannelLink")]
        public string WhatsappChannelLink { get; set; } = "";

        [BsonElement("instagramLink")]
        public string InstagramLink { get; set; } = "";

        [BsonElement("facebookLink")]
        public string FacebookLink { get; set; } = "";

        [BsonElement("telegramLink")]
        public string TelegramLink { get; set; } = "";

        [BsonElement("learningHubLink")]
        public string LearningHubLink { get; set; } = "";

        [BsonElement("supportEmail")]
        public string SupportEmail { get; set; } = "";

        [BsonElement("whatsappNumber")]
        public string WhatsappNumber { get; set; } = "";

        [BsonElement("infoMessages")]
        public InfoMessages InfoMessages { get; set; } = new();

        // The Google Pay account students pay to (shown on the payment screen)
        [BsonElement("googlePayment")]
        public GooglePayment GooglePayment { get; set; } = new();

        // Home-screen banners, in the order the app shows them (uploaded with POST /api/AppSettings/banner)
        [BsonElement("banners")]
        public List<AppBanner> Banners { get; set; } = new();

        // Before several banners were allowed: the one banner. Only read (see AllBanners) and cleared on the next save
        [BsonElement("bannerUrl")]
        [BsonIgnoreIfNull]
        public string? LegacyBannerUrl { get; set; }

        [BsonElement("bannerKey")]
        [BsonIgnoreIfNull]
        public string? LegacyBannerKey { get; set; }

        // The banners, with an older single banner counted as the first one
        public List<AppBanner> AllBanners() =>
            Banners.Count > 0 || string.IsNullOrWhiteSpace(LegacyBannerUrl)
                ? Banners
                : new List<AppBanner> { new() { Url = LegacyBannerUrl, Key = LegacyBannerKey } };

        // Entered by the admin; the other figures on the home screen are calculated
        // Stored under a new name: older documents hold "totalPassed" as a single number, which is now ignored
        [BsonElement("totalPassedList")]
        public List<PassedCount> TotalPassed { get; set; } = new();

        [BsonElement("updatedAt")]
        public DateTime? UpdatedAt { get; set; }
    }

    // One home-screen banner; Key is only for deleting it from storage
    [BsonIgnoreExtraElements]
    public class AppBanner
    {
        [BsonElement("url")]
        public string Url { get; set; } = "";

        [BsonElement("key")]
        public string? Key { get; set; }
    }

    [BsonIgnoreExtraElements]
    public class GooglePayment
    {
        [BsonElement("name")]
        public string Name { get; set; } = "";

        [BsonElement("phoneNumber")]
        public string PhoneNumber { get; set; } = "";
    }

    // One "Total Passed" entry, e.g. { name: "TNPSC", mark: 50 }
    [BsonIgnoreExtraElements]
    public class PassedCount
    {
        [BsonElement("name")]
        public string Name { get; set; } = "";

        [BsonElement("mark")]
        public decimal Mark { get; set; }
    }

    // Text shown when the user taps the Info icon on each screen of the mobile app
    [BsonIgnoreExtraElements]
    public class InfoMessages
    {
        [BsonElement("login")]
        public string Login { get; set; } = "";

        [BsonElement("payment")]
        public string Payment { get; set; } = "";

        [BsonElement("batch")]
        public string Batch { get; set; } = "";

        [BsonElement("quiz")]
        public string Quiz { get; set; } = "";
    }
}
