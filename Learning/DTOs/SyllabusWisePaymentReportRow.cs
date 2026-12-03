namespace LearningBackendAPI.DTOs
{
    // One row of the syllabus wise payments Excel export
    public class SyllabusWisePaymentReportRow
    {
        public string? ApplicationNo { get; set; }
        public string FirstName { get; set; } = "";
        public string LastName { get; set; } = "";
        public string? District { get; set; }
        public string Email { get; set; } = "";
        public string PhoneNumber { get; set; } = "";
        // The plan's title, as it was when the payment was made
        public string SyllabusName { get; set; } = "";
        public string Status { get; set; } = "";
        // The plan's fee, and what the student has paid so far
        public decimal Amount { get; set; }
        public decimal PaidAmount { get; set; }
        public string? TransactionReference { get; set; }
    }
}
