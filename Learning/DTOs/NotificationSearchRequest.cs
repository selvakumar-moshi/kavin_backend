namespace LearningBackendAPI.DTOs
{
    public class NotificationSearchRequest
    {
        // Optional: "all" (or left out) returns every type; or only "Flash Notification", "Job Notification" or "Agency Notification"
        public string? NotificationType { get; set; }
        public string? SearchTerm { get; set; }
        // Optional filters; every one that is sent must match (exact id). Left out or empty = not filtered.
        // syllabusId: the notifications of this Syllabus Wise plan (the app's syllabus section)
        public string? SyllabusId { get; set; }
        // courseId / batchId: the notifications picked for this course / batch (Free or Paid; the app's course section)
        public string? CourseId { get; set; }
        public string? BatchId { get; set; }
        // true (students): the bell's list - Flash Notifications only once they were pushed, none this student cleared, newest first. Each item carries isRead.
        public bool? Bell { get; set; }
        public Dictionary<string, string>? GlobalFilter { get; set; }
        public int PageNumber { get; set; } = 1;
        public int PageSize { get; set; } = 10;
    }

    // Body of mark-read and clear
    public class NotificationIdsRequest
    {
        public List<string>? Ids { get; set; }
    }
}
