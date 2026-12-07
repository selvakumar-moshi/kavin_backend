namespace LearningBackendAPI.DTOs
{
    public class ContentViewRequest
    {
        // studyMaterial, videoMaterial, questionPaper, syllabusMaterial or quiz (any case)
        public string? ContentType { get; set; }
        public string? ContentId { get; set; }
    }
}
