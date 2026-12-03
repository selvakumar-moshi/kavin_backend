namespace LearningBackendAPI.DTOs
{
    public class BatchCreateRequest
    {
        public string? Title { get; set; }
        public string? Description { get; set; }
        public string? CourseId { get; set; }
        public DateTime? BatchFrom { get; set; }
        public DateTime? BatchTo { get; set; }
        // Optional date and time (send an ISO time with Z or an offset) when the batch expires. When sent, the batch expires
        // exactly then and BatchTo no longer decides; when left out it expires at the end of BatchTo
        public DateTime? ExpireAt { get; set; }
        public string? WhatsAppLink { get; set; }
        public string? TelegramLink { get; set; }
        // Optional PDF shown in the mobile app (max 10 MB)
        public IFormFile? File { get; set; }
        // true sends every student a push that a new batch is available
        public bool? SendPush { get; set; }
    }

    public class BatchUpdateRequest
    {
        public string? Title { get; set; }
        // Leave out to keep it; send "" to clear it
        public string? Description { get; set; }
        public string? CourseId { get; set; }
        public DateTime? BatchFrom { get; set; }
        public DateTime? BatchTo { get; set; }
        // Same as on create; only changes when sent
        public DateTime? ExpireAt { get; set; }
        public string? WhatsAppLink { get; set; }
        public string? TelegramLink { get; set; }
        // A new PDF replaces the current one
        public IFormFile? File { get; set; }
        // true removes the current PDF (ignored when a new File is sent)
        public bool? RemoveFile { get; set; }
        // true sends a push to the students enrolled in this batch (not dropped), e.g. when the expiry date is extended
        public bool? SendPush { get; set; }
    }
}
