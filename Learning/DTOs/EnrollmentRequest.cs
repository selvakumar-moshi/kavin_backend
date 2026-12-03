namespace LearningBackendAPI.DTOs
{
    public class UpdateEnrollmentStatusRequest
    {
        public string? Status { get; set; }
        public string? PaymentMethod { get; set; }
        public string? TransactionReference { get; set; }
        // Status Rejected only: a payment to drop because it is wrong (a paymentId from the enrollment's payments). Left out, every payment
        // keeps counting and the student pays the pending balance - unless the payments already cover the fee, then the latest is dropped.
        public string? PaymentId { get; set; }
        // Verified / Rejected / Dropped: push the student about it. Left out = true; false skips the push.
        public bool? SendPush { get; set; }
    }

    public class EnrollRequest
    {
        public string? CourseId { get; set; }
        public string? BatchId { get; set; }
    }

    // POST /api/Enrollment/{id}/payment-attachment (multipart/form-data)
    public class PaymentAttachmentRequest
    {
        // GPay / PhonePe / UPI screenshot (JPG, PNG or WEBP, up to 5 MB)
        public IFormFile? File { get; set; }
        // The UPI transaction ID / UTR shown in the payment app (6-35 letters or digits). An ID already used for another payment is refused.
        public string? TransactionId { get; set; }
        // Required: the amount shown in this screenshot (read with ML Kit). A student paying in parts uploads one screenshot per
        // payment; the admin can only verify once the amounts add up to the course fee.
        public decimal? Amount { get; set; }
        // The date and time shown in the screenshot (send an ISO time, with an offset such as +05:30 if you have it)
        public DateTime? TransactionDate { get; set; }
    }

    public class PaymentInfoResponse
    {
        public string UpiId { get; set; } = "";
        public string PayeeName { get; set; } = "";
    }
}
