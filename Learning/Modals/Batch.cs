using MongoDB.Bson;
using MongoDB.Bson.Serialization.Attributes;

namespace LearningBackendAPI.Models
{
    [BsonIgnoreExtraElements]
    public class Batch
    {
        [BsonId]
        [BsonRepresentation(BsonType.ObjectId)]
        public string Id { get; set; } = null!;

        [BsonElement("title")]
        public string Title { get; set; } = null!;

        [BsonElement("description")]
        public string? Description { get; set; }

        [BsonElement("courseId")]
        public string CourseId { get; set; } = null!;

        [BsonElement("courseName")]
        public string CourseName { get; set; } = null!;

        [BsonElement("batchFrom")]
        public DateTime BatchFrom { get; set; }

        [BsonElement("batchTo")]
        public DateTime BatchTo { get; set; }

        // When the batch stops accepting students (date and time, UTC). When set it decides expiry instead of BatchTo;
        // batches without it still expire at the end of BatchTo
        [BsonElement("expireAt")]
        public DateTime? ExpireAt { get; set; }

        [BsonElement("whatsAppLink")]
        public string? WhatsAppLink { get; set; }

        [BsonElement("telegramLink")]
        public string? TelegramLink { get; set; }

        // Optional PDF for the mobile app (uploaded to S3); PdfKey is only for replacing / deleting it
        [BsonElement("pdfUrl")]
        public string? PdfUrl { get; set; }

        [BsonElement("pdfName")]
        public string? PdfName { get; set; }

        [BsonElement("pdfKey")]
        [System.Text.Json.Serialization.JsonIgnore]
        public string? PdfKey { get; set; }

        [BsonElement("createdAt")]
        public DateTime CreatedAt { get; set; }

        [BsonElement("updatedAt")]
        public DateTime? UpdatedAt { get; set; }

        // Students only, filled on read (not stored): true until this student opens it (the "(New)" badge). Left out for admins.
        [BsonIgnore]
        [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
        public bool? IsNew { get; set; }

        // Only filled in the response of create / update (not stored): whether sendPush was true, and how the push went - None (not
        // sent), Sent, PartiallyFailed or Failed with pushMessage saying why
        [BsonIgnore]
        [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
        public bool? SendPush { get; set; }

        [BsonIgnore]
        [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
        public string? PushStatus { get; set; }

        [BsonIgnore]
        [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
        public string? PushMessage { get; set; }

        [BsonIgnore]
        public bool IsExpired => ExpireAt.HasValue ? DateTime.UtcNow >= ExpireAt.Value : BatchTo.Date < DateTime.UtcNow.Date;
    }
}
