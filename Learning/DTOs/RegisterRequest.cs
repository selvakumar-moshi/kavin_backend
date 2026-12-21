namespace LearningBackendAPI.DTOs
{
    public class RegisterRequest
    {
        public string FirstName { get; set; } = null!;
        public string LastName { get; set; } = null!;
        public string Email { get; set; } = null!;
        public string PhoneNumber { get; set; } = null!;
        public string District { get; set; } = null!;
        // Optional (older app versions don't send them): postal address and 6-digit pincode
        public string? Address { get; set; }
        public string? Pincode { get; set; }
        public string Password { get; set; } = null!;
        public string ConfirmPassword { get; set; } = null!;
    }
}