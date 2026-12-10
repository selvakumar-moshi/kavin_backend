using MongoDB.Bson;
using MongoDB.Bson.Serialization.Attributes;

namespace LearningBackendAPI.Models
{
    [BsonIgnoreExtraElements]
    public class QuestionPaper : LearningBackendAPI.Services.IContentPushResult
    {
        // Module the mobile app opens when the push is tapped (free text, as the app's module routing expects). Kept until changed.
        [BsonElement("moduleName")]
        public string? ModuleName { get; set; }

        // Only in the create / update response (not stored): whether sendPush was true and how the push went
        [BsonIgnore]
        [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
        public bool? SendPush { get; set; }

        [BsonIgnore]
        [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
        public string? PushStatus { get; set; }

        [BsonIgnore]
        [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
        public string? PushMessage { get; set; }
        [BsonId]
        [BsonRepresentation(BsonType.ObjectId)]
        public string Id { get; set; } = null!;

        [BsonElement("title")]
        public string Title { get; set; } = null!;

        [BsonElement("description")]
        public string Description { get; set; } = null!;

        [BsonElement("pdfUrl")]
        public string PdfUrl { get; set; } = null!;

        [BsonElement("pdfFileName")]
        public string PdfFileName { get; set; } = null!;

        [BsonElement("courseId")]
        public string CourseId { get; set; } = null!;

        [BsonElement("batchId")]
        public string? BatchId { get; set; }

        [BsonElement("batchTitle")]
        public string? BatchTitle { get; set; }

        [BsonElement("materialToView")]
        public string MaterialToView { get; set; } = null!;

        [BsonElement("createdAt")]
        public DateTime CreatedAt { get; set; }

        // Students only, filled on read (not stored): true until this student opens it (the "(New)" badge). Left out for admins.
        [BsonIgnore]
        [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
        public bool? IsNew { get; set; }

        [BsonElement("updatedAt")]
        public DateTime? UpdatedAt { get; set; }
    }
}
