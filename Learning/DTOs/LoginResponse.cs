using System.Text.Json.Serialization;

namespace LearningBackendAPI.DTOs
{
    public class LoginResponse
    {
        public string Token { get; set; } = null!;
        public UserDto User { get; set; } = null!;
        // True when the user logged in with an admin-issued temporary password; the app should open the
        // Reset Password screen instead of the dashboard until POST /api/Auth/change-password succeeds
        public bool MustChangePassword { get; set; }
    }

    public class UserDto
    {
        [JsonPropertyName("userId")]
        public string Id { get; set; } = null!;
        public string? ApplicationNo { get; set; }
        public string FirstName { get; set; } = null!;
        public string LastName { get; set; } = null!;
        public string Email { get; set; } = null!;
        public string PhoneNumber { get; set; } = null!;
        public string? District { get; set; }
        public string? Address { get; set; }
        public string? Pincode { get; set; }
        public string Role { get; set; } = null!;
        public string ProfileImage { get; set; } = "";
        public DateTime CreatedAt { get; set; }
        public DateTime? UpdatedAt { get; set; }
        public string? EnrollmentId { get; set; }
        public string? EnrollmentStatus { get; set; }
        public bool MustChangePassword { get; set; }
        // Admin views only (POST /api/User list); left null everywhere else, e.g. login
        // Last time this student uploaded a payment screenshot (course or syllabus wise); admin list only
        public DateTime? PaymentUploadedAt { get; set; }
        public string? SavedDeviceId { get; set; }
        public DateTime? DeviceRegisteredAt { get; set; }
        public DateTime? LastLoginDate { get; set; }
    }
}