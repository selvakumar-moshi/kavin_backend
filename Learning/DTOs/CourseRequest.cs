namespace LearningBackendAPI.DTOs
{
    public class CourseRequest
    {
        public string? CourseName { get; set; }
        public string? CourseDescription { get; set; }
        public decimal? CourseAmount { get; set; }
        // Create: true pushes every student that a new course is available.
        // Update: true pushes the students enrolled in this course (not dropped) that it was updated
        public bool? SendPush { get; set; }
    }
}