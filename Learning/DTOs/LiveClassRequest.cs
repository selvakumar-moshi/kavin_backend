namespace LearningBackendAPI.DTOs
{
    // POST / PUT /api/LiveClasses. On update only the fields that are sent change.
    // "status" is accepted but ignored: it is always worked out from date, startTime and endTime.
    public class LiveClassRequest
    {
        public string? Title { get; set; }
        // Module the mobile app opens from the push (free text). Update: leave out to keep it, send "" to clear it
        public string? ModuleName { get; set; }
        // true sends a push to the students who purchased the course (or syllabus) this belongs to
        public bool? SendPush { get; set; }
        public string? Description { get; set; }
        // "Paid" (only students enrolled in this course + batch see it) or "Free" (every student). Defaults to Paid on create.
        public string? LiveClassesType { get; set; }
        // Required for Paid; optional for Free. On update, leave out to keep, send "" to clear (Free only).
        public string? CourseId { get; set; }
        public string? BatchId { get; set; }
        // Optional http(s) links. On update, leave out to keep, send "" to clear.
        public string? YouTubeLink { get; set; }
        public string? GoogleMeetLink { get; set; }
        // "yyyy-MM-dd" (an ISO date-time such as "2026-11-20T00:00:00Z" is also accepted: only the date part is used)
        public string? Date { get; set; }
        // "HH:mm" (24 hour) or "h:mm AM/PM"
        public string? StartTime { get; set; }
        public string? EndTime { get; set; }
        public string? Status { get; set; }
    }
}
