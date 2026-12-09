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

        // Home-screen banner, uploaded from the admin panel (POST /api/AppSettings/banner). BannerKey is only for replacing / deleting it
        [BsonElement("bannerUrl")]
        public string? BannerUrl { get; set; }

        [BsonElement("bannerKey")]
        public string? BannerKey { get; set; }

        // Entered by the admin; the other figures on the home screen are calculated
        [BsonElement("totalPassed")]
        public long TotalPassed { get; set; }

        [BsonElement("updatedAt")]
        public DateTime? UpdatedAt { get; set; }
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
