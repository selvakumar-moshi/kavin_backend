namespace LearningBackendAPI.DTOs
{
    public class CourseEnrollmentReportRow
    {
        public string FirstName { get; set; } = "";
        public string LastName { get; set; } = "";
        public string? ApplicationNo { get; set; }
        public string Email { get; set; } = "";
        public string PhoneNumber { get; set; } = "";
        public string? District { get; set; }
        public string? BatchTitle { get; set; }
        public string Status { get; set; } = "";
        // What the batch was bought for, and the payment's transaction reference
        public decimal Amount { get; set; }
        // Uploaded so far (TransactionReference below then lists every payment's reference, comma separated)
        public decimal PaidAmount { get; set; }
        public string? TransactionReference { get; set; }
    }
}
