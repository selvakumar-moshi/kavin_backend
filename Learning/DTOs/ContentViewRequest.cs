namespace LearningBackendAPI.DTOs
{
    public class ContentViewRequest
    {
        // studyMaterial, videoMaterial, questionPaper, syllabusMaterial, quiz, bookStall, batch or syllabusPlan (any case)
        public string? ContentType { get; set; }
        public string? ContentId { get; set; }
    }
}
