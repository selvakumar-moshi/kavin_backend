namespace LearningBackendAPI.DTOs
{
    // POST /api/AppSettings/banner (multipart/form-data)
    public class AppBannerRequest
    {
        // JPG, PNG or WEBP, max 5 MB
        public IFormFile? Image { get; set; }
    }

    // POST /api/AppRating - a student rating the app
    public class AppRatingRequest
    {
        // 1 to 5 (whole stars)
        public int? Rating { get; set; }
        // Optional feedback, up to 500 characters
        public string? Comment { get; set; }
    }

    public class AppRatingResponse
    {
        // The student's own rating, or null if they haven't rated yet
        public int? Rating { get; set; }
        public string? Comment { get; set; }
        public DateTime? RatedAt { get; set; }
        // Across all students (one decimal; 0 when nobody has rated)
        public double AverageRating { get; set; }
        public long TotalRatings { get; set; }
    }
}
