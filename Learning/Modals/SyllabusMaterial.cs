using MongoDB.Bson;
using MongoDB.Bson.Serialization.Attributes;

namespace LearningBackendAPI.Models
{
    // A PDF filed under a folder (and sub folder) from GET /api/Folder. A student sees it once a verified
    // syllabus wise payment covers its folder.
    [BsonIgnoreExtraElements]
    public class SyllabusMaterial : LearningBackendAPI.Services.IContentPushResult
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
        public string Id { get; set; } = string.Empty;

        [BsonElement("title")]
        public string Title { get; set; } = string.Empty;

        [BsonElement("description")]
        public string? Description { get; set; }

        [BsonElement("folderId")]
        public string FolderId { get; set; } = string.Empty;

        [BsonElement("subFolderId")]
        public string? SubFolderId { get; set; }

        [BsonElement("pdfUrl")]
        public string PdfUrl { get; set; } = string.Empty;

        [BsonElement("pdfKey")]
        public string PdfKey { get; set; } = string.Empty;

        // The uploaded file's own name, e.g. "TNPSC-History.pdf"
        [BsonElement("pdfFileName")]
        public string PdfFileName { get; set; } = string.Empty;

        // "study" (a PDF), "video" (a link) or "all" (both). Materials saved before this field existed are PDFs, so read as "study"
        [BsonElement("syllabusType")]
        public string SyllabusType { get; set; } = Utils.Constants.SyllabusTypes.Study;

        // Video (or other) link, e.g. a YouTube URL. Required for "video" and "all"
        [BsonElement("link")]
        public string? Link { get; set; }

        [BsonElement("createdAt")]
        public DateTime CreatedAt { get; set; }

        // Students only, filled on read (not stored): true until this student opens it (the "(New)" badge). Left out for admins.
        [BsonIgnore]
        [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
        public bool? IsNew { get; set; }

        [BsonElement("updatedAt")]
        public DateTime? UpdatedAt { get; set; }

        // Looked up on read from the folder tree, so a renamed folder shows its new name
        [BsonIgnore]
        public string? FolderName { get; set; }

        [BsonIgnore]
        public string? SubFolderName { get; set; }

        // Every sub folder from the folder's first level down to SubFolderName, joined by "/"
        [BsonIgnore]
        public string? SubFolderPath { get; set; }
    }
}
