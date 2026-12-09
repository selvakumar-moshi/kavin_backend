namespace LearningBackendAPI.DTOs
{
    // Sent as multipart/form-data (so the image can be uploaded with the course)
    public class CourseRequest
    {
        public string? CourseName { get; set; }
        public string? CourseDescription { get; set; }
        public decimal? CourseAmount { get; set; }
        // Optional course image shown in the mobile app: JPG, PNG or WEBP, max 5 MB. On update a new image replaces the current one
        public IFormFile? Image { get; set; }
        // Update only: true removes the current image (ignored when a new Image is sent)
        public bool? RemoveImage { get; set; }
        // Create: true pushes every student that a new course is available.
        // Update: true pushes the students enrolled in this course (not dropped) that it was updated
        public bool? SendPush { get; set; }
    }
}
