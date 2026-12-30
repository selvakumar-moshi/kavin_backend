using System.ComponentModel.DataAnnotations;

namespace LearningBackendAPI.DTOs
{
    public class QuestionPaperRequest
    {
        public string? Title { get; set; }
        // true sends a push to the students who purchased the course (or syllabus) this belongs to
        public bool? SendPush { get; set; }

        [DisplayFormat(ConvertEmptyStringToNull = false)]
        public string? Description { get; set; }
        public string? CourseId { get; set; }
        public string? BatchId { get; set; }
        public string? MaterialToView { get; set; }
        public IFormFile? PdfFile { get; set; }
    }
}
