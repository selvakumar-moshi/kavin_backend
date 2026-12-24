using System.Text.Json.Serialization;
using MongoDB.Bson;
using MongoDB.Bson.Serialization.Attributes;

namespace LearningBackendAPI.Models
{
    [BsonIgnoreExtraElements]
    public class Notification : LearningBackendAPI.DTOs.IFolderTrail
    {
        [BsonId]
        [BsonRepresentation(BsonType.ObjectId)]
        public string Id { get; set; } = null!;

        [BsonElement("title")]
        public string? Title { get; set; }

        [BsonElement("description")]
        public string? Description { get; set; }

        [BsonElement("link")]
        public string? Link { get; set; }

        // "Flash Notification", "Job Notification" or "Agency Notification" (its logo is the attachment: attachmentUrl). Notifications saved before types existed (or as "Push Notification") are Flash.
        [BsonElement("notificationType")]
        public string NotificationType { get; set; } = Utils.Constants.NotificationTypes.Flash;

        // StartDate and EndDate are both optional
        [BsonElement("startDate")]
        public DateTime? StartDate { get; set; }

        [BsonElement("endDate")]
        public DateTime? EndDate { get; set; }

        // Optional attached file (PDF or image) - uploaded with the create / update request
        [BsonElement("attachmentUrl")]
        public string? AttachmentUrl { get; set; }

        [BsonElement("attachmentName")]
        public string? AttachmentName { get; set; }

        [BsonElement("attachmentKey")]
        [JsonIgnore]
        public string? AttachmentKey { get; set; }

        // Where tapping the notification opens: the module (id from GET /api/Module) and, optionally, the card / item inside it.
        [BsonElement("moduleId")]
        public string? ModuleId { get; set; }

        [BsonElement("itemId")]
        public string? ItemId { get; set; }

        // Where tapping opens: any text the admin enters (e.g. "Govnt Job"). Stored as sent and not checked against the modules -
        // the app decides the screen from it. Notifications saved earlier with only a ModuleId get the module's name on read.
        [BsonElement("moduleName")]
        public string? ModuleName { get; set; }

        // Looked up from ModuleId when the notification is returned (older notifications only); not stored

        [BsonIgnore]
        public string? ModuleRoute { get; set; }

        // The module's itemType: which kind of id itemId is (course, batch, quiz ...)
        [BsonIgnore]
        public string? ItemType { get; set; }

        // Agency Notifications only: the folder / sub folder (ids from GET /api/Folder) it is filed under. Null on other types.
        [BsonElement("folderId")]
        public string? FolderId { get; set; }

        [BsonElement("subFolderId")]
        public string? SubFolderId { get; set; }

        // Looked up on read from the folder tree (not stored), so a renamed folder shows its new name. SubFolderPath is every sub
        // folder from the folder's first level down to SubFolderName, joined by "/".
        [BsonIgnore]
        public string? FolderName { get; set; }

        [BsonIgnore]
        public string? SubFolderName { get; set; }

        [BsonIgnore]
        public string? SubFolderPath { get; set; }

        // Also looked up on read: the pictures for the folder, the sub folder, and every level of SubFolderPath
        // ([{ id, name, imageUrl }, ...], first level down to the sub folder) - the same as on quizzes
        [BsonIgnore]
        public string? FolderImageUrl { get; set; }

        [BsonIgnore]
        public string? SubFolderImageUrl { get; set; }

        [BsonIgnore]
        public List<LearningBackendAPI.DTOs.FolderNodeInfo>? SubFolderPathNodes { get; set; }

        // Flash Notifications only: "Paid" (only students who bought the course / batch) or "Free" (everyone). It is a shortcut for
        // the audience: Paid sets audienceType to Batch (batchId given) or Course, Free sets it to All. Null on Job Notifications
        // and on notifications saved before it existed.
        [BsonElement("courseType")]
        public string? CourseType { get; set; }

        // Who the notification is for: All (default, also for notifications saved before audiences existed), Course, Batch,
        // Users (specific students) or SyllabusPaid (students with a verified syllabusWise payment). It filters the in-app
        // list for students and is the audience of the push.
        [BsonElement("audienceType")]
        public string AudienceType { get; set; } = Utils.Constants.NotificationAudiences.All;

        // Flash / System Notifications: the Syllabus Wise plan (id from the syllabus wise plans) it belongs to. The app shows it in that
        // syllabus's section. With courseType Paid and no users picked, only students with a verified payment for this plan get it.
        [BsonElement("syllabusId")]
        public string? SyllabusId { get; set; }

        [BsonElement("courseId")]
        public string? CourseId { get; set; }

        [BsonElement("batchId")]
        public string? BatchId { get; set; }

        [BsonElement("userIds")]
        public List<string>? UserIds { get; set; }

        // The window the notification is shown to students in the app (UTC): from PushStartDate (null = right away) until
        // PushEndDate (null = never expires). Admins always see it. Also when the push goes out: at PushStartDate if that is in the future, otherwise right away.
        [BsonElement("pushStartDate")]
        public DateTime? PushStartDate { get; set; }

        [BsonElement("pushEndDate")]
        public DateTime? PushEndDate { get; set; }

        // Push delivery. SendPush is separate from NotificationType: a Flash or a Job notification can be pushed or not.
        [BsonElement("sendPush")]
        public bool SendPush { get; set; }

        // When the push goes out (UTC); a push without a schedule is queued for "now"
        [BsonElement("pushScheduledAt")]
        public DateTime? PushScheduledAt { get; set; }

        // None, Scheduled, Sending, Sent, PartiallyFailed, Failed or Cancelled
        [BsonElement("pushStatus")]
        public string PushStatus { get; set; } = Utils.Constants.PushStatuses.None;

        [BsonElement("pushClaimedAt")]
        [JsonIgnore]
        public DateTime? PushClaimedAt { get; set; }

        [BsonElement("pushSentAt")]
        public DateTime? PushSentAt { get; set; }

        // Devices targeted / accepted by FCM / rejected. "Accepted" means FCM took the message, not that it was seen.
        [BsonElement("pushTargetCount")]
        public int PushTargetCount { get; set; }

        [BsonElement("pushSuccessCount")]
        public int PushSuccessCount { get; set; }

        [BsonElement("pushFailureCount")]
        public int PushFailureCount { get; set; }

        [BsonElement("pushError")]
        public string? PushError { get; set; }

        // System Notifications (automatic pushes): the data keys the push carried (type, courseId, batchId, status ...)
        [BsonElement("data")]
        public Dictionary<string, string>? Data { get; set; }

        // Students who deleted it from their own list. Only hides it for them; never returned.
        [BsonElement("hiddenBy")]
        [JsonIgnore]
        public List<string>? HiddenBy { get; set; }

        // Students who opened it or marked it as read; never returned (a student gets isRead instead)
        [BsonElement("readBy")]
        [JsonIgnore]
        public List<string>? ReadBy { get; set; }

        // Students who cleared it from their bell. Unlike hiddenBy it stays in the other lists (Government Jobs, Recruitment Board).
        [BsonElement("clearedBy")]
        [JsonIgnore]
        public List<string>? ClearedBy { get; set; }

        // Whether the student asking has read it. Filled in for students only, not stored.
        [BsonIgnore]
        public bool? IsRead { get; set; }

        [BsonElement("createdAt")]
        public DateTime CreatedAt { get; set; }

        [BsonElement("updatedAt")]
        public DateTime? UpdatedAt { get; set; }
    }
}
