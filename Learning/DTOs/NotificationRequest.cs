namespace LearningBackendAPI.DTOs
{
    public class NotificationCreateRequest
    {
        // Every field is optional. For an "Agency Notification" the logo is the File, and must be an image.
        // NotificationType: "Flash Notification" (default), "Job Notification", "Agency Notification" or "System Notification". An Agency
        // Notification has no dates and always goes to everyone. A System Notification works like Flash (audience, pushStartDate /
        // pushEndDate) but is filed as System, so the app shows it in the bell, pushed or not.
        public string? NotificationType { get; set; }
        public string? Title { get; set; }
        public string? Description { get; set; }
        public string? Link { get; set; }
        public DateTime? StartDate { get; set; }
        public DateTime? EndDate { get; set; }
        // Optional attachment: a PDF, or a JPG / PNG / WEBP image, up to 10 MB
        public IFormFile? File { get; set; }

        // Where tapping opens, any type: the module's name as in GET /api/Module (case and extra spaces ignored). The app routes on it.
        public string? ModuleName { get; set; }

        // Agency Notification only (ignored for other types): ids from GET /api/Folder. SubFolderId is needed when the folder has
        // sub folders, and must be the deepest level.
        public string? FolderId { get; set; }
        public string? SubFolderId { get; set; }

        // Flash Notification only (ignored for Job Notifications): "Paid" = only students who bought courseId (and batchId, if sent);
        // "Free" = everyone. Paid needs courseId. It decides the audience, so audienceType may be left out or must agree with it.
        public string? CourseType { get; set; }

        // Audience: All (default), Course (courseId), Batch (batchId) , Users (userIds) or SyllabusPaid
        public string? AudienceType { get; set; }
        // Flash / System only: a Syllabus Wise plan id. With courseType Paid (and no userIds) the notification goes only to students who
        // bought that syllabus; courseId / batchId must then be left out. The app also uses it to show the notification in that syllabus's section.
        // On update: left out keeps it, "" clears it.
        public string? SyllabusId { get; set; }
        public string? CourseId { get; set; }
        public string? BatchId { get; set; }
        public List<string>? UserIds { get; set; }
        // Shortcut for one student (added to userIds). When userId / userIds are sent the notification goes to exactly those
        // students; courseType, audienceType, courseId and batchId are ignored
        public string? UserId { get; set; }

        // Flash Notifications: show it to students from PushStartDate until PushEndDate (date and time; send an ISO time with Z or an
        // offset). Both optional. With sendPush, a future PushStartDate is also when the push goes out.
        // Job Notifications ignore these and use StartDate / EndDate instead (and Flash ignores StartDate / EndDate).
        // Job Notifications also ignore courseType, audienceType, courseId, batchId and users - they always go to everyone.
        public DateTime? PushStartDate { get; set; }
        public DateTime? PushEndDate { get; set; }

        // true also sends a push to the audience's devices: within seconds of saving, or at PushStartDate if that is still in the future.
        public bool? SendPush { get; set; }
    }

    public class NotificationUpdateRequest
    {
        public string? NotificationType { get; set; }
        public string? Title { get; set; }
        public string? Description { get; set; }
        public string? Link { get; set; }
        public DateTime? StartDate { get; set; }
        public DateTime? EndDate { get; set; }
        // Passing a file replaces the current attachment
        public IFormFile? File { get; set; }
        // Where tapping opens (see create). Left out keeps the current module; "" clears it.
        public string? ModuleName { get; set; }
        // Agency Notification only: sending either one re-files it (see create)
        public string? FolderId { get; set; }
        public string? SubFolderId { get; set; }
        // true removes the current attachment (ignored when a new File is passed)
        public bool? RemoveFile { get; set; }

        // Audience and push settings; only a push that hasn't gone out yet can be changed - use
        // POST /api/Notification/{id}/push to send again
        // Flash Notification only: "Paid" or "Free" (see create). Ignored for Job Notifications.
        public string? CourseType { get; set; }
        public string? AudienceType { get; set; }
        // Flash / System only: a Syllabus Wise plan id. With courseType Paid (and no userIds) the notification goes only to students who
        // bought that syllabus; courseId / batchId must then be left out. The app also uses it to show the notification in that syllabus's section.
        // On update: left out keeps it, "" clears it.
        public string? SyllabusId { get; set; }
        public string? CourseId { get; set; }
        public string? BatchId { get; set; }
        public List<string>? UserIds { get; set; }
        public string? UserId { get; set; }
        public DateTime? PushStartDate { get; set; }
        public DateTime? PushEndDate { get; set; }
        public bool? SendPush { get; set; }
    }
}
