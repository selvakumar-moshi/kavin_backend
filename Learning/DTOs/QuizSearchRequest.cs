namespace LearningBackendAPI.DTOs
{
    public class QuizSearchRequest
    {
        public string? CourseId { get; set; }
        public string? SearchTerm { get; set; }
        // Optional tab filter: "competitive", "school", "previousYear" or "syllabusWise"
        public string? QuizType { get; set; }
        // Optional access filter: "Free" or "Paid"
        public string? QuizToView { get; set; }
        // Optional filters for previousYear, syllabusWise and school quizzes (ids from GET /api/Folder)
        public string? FolderId { get; set; }
        public string? SubFolderId { get; set; }
        // Admin only: "Draft" (saved, not published - including unfinished ones) or "Published". Left out = both
        public string? Status { get; set; }
        public Dictionary<string, string>? GlobalFilter { get; set; }
        public int PageNumber { get; set; } = 1;
        public int PageSize { get; set; } = 10;
    }
}
