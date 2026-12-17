using System.Text.Json.Serialization;
using MongoDB.Bson;
using MongoDB.Bson.Serialization.Attributes;

namespace LearningBackendAPI.Models
{
    // One payment screenshot of an enrollment. A student can pay in parts, so an enrollment has a list of these.
    [BsonIgnoreExtraElements]
    public class EnrollmentPayment
    {
        [BsonElement("paymentId")]
        public string PaymentId { get; set; } = Guid.NewGuid().ToString("N");

        // Read from the screenshot by the mobile app, so the admin must still check it against the image
        [BsonElement("amount")]
        public decimal Amount { get; set; }

        [BsonElement("transactionReference")]
        public string TransactionReference { get; set; } = string.Empty;

        // The date and time shown in the screenshot
        [BsonElement("transactionDate")]
        public DateTime? TransactionDate { get; set; }

        [BsonElement("screenshot")]
        public string? Screenshot { get; set; }

        [BsonElement("screenshotKey")]
        [JsonIgnore]
        public string? ScreenshotKey { get; set; }

        [BsonElement("uploadedAt")]
        public DateTime UploadedAt { get; set; }

        // false once the admin rejects this payment: it is kept for the record but no longer counts towards PaidAmount
        [BsonElement("counted")]
        public bool Counted { get; set; } = true;

        [BsonElement("rejectedAt")]
        public DateTime? RejectedAt { get; set; }
    }

    [BsonIgnoreExtraElements]
    public class Enrollment : LearningBackendAPI.Services.IRefundable
    {
        [BsonId]
        [BsonRepresentation(BsonType.ObjectId)]
        [JsonPropertyName("enrollmentId")]
        public string Id { get; set; } = null!;

        [BsonElement("userId")]
        public string UserId { get; set; } = null!;

        [BsonElement("courseId")]
        public string CourseId { get; set; } = null!;

        [BsonElement("courseName")]
        public string CourseName { get; set; } = null!;

        [BsonElement("batchId")]
        public string? BatchId { get; set; }

        [BsonElement("batchTitle")]
        public string? BatchTitle { get; set; }

        [BsonElement("courseAmount")]
        public decimal CourseAmount { get; set; }

        [BsonElement("totalAmount")]
        public decimal TotalAmount { get; set; }

        [BsonElement("paymentMethod")]
        public string? PaymentMethod { get; set; }

        [BsonElement("transactionReference")]
        public string? TransactionReference { get; set; }

        [BsonElement("paymentScreenshot")]
        public string? PaymentScreenshot { get; set; }

        [BsonElement("paymentScreenshotKey")]
        [JsonIgnore]
        public string? PaymentScreenshotKey { get; set; }

        // When the student uploaded the payment screenshot (the latest upload, if it was re-submitted)
        [BsonElement("paymentUploadedAt")]
        public DateTime? PaymentUploadedAt { get; set; }

        // Every screenshot the student uploaded, each with the amount and date they sent. The fields above hold the latest one.
        [BsonElement("payments")]
        public List<EnrollmentPayment> Payments { get; set; } = new();

        // What the student says they paid (admin confirms against the screenshots); only payments that still count
        [BsonIgnore]
        public decimal PaidAmount => (Payments ?? new()).Where(p => p.Counted).Sum(p => p.Amount);

        // Still to pay before the admin can verify; 0 once verified
        [BsonIgnore]
        public decimal PendingAmount => Status == LearningBackendAPI.Utils.Constants.EnrollmentStatuses.Verified ? 0 : Math.Max(0, CourseAmount - PaidAmount);

        // For the mobile app: AwaitingPayment, UnderReview, BalanceDue (rejected, balance left), RejectedFullyPaid (rejected, nothing left to pay), Completed or Dropped
        [BsonIgnore]
        public string PaymentState
        {
            get
            {
                var s = LearningBackendAPI.Utils.Constants.EnrollmentStatuses.Verified;
                if (Status == s) return "Completed";
                if (Status == LearningBackendAPI.Utils.Constants.EnrollmentStatuses.Dropped) return "Dropped";
                if (Status == LearningBackendAPI.Utils.Constants.EnrollmentStatuses.Rejected)
                    return PendingAmount > 0 ? "BalanceDue" : "RejectedFullyPaid";
                var hasPayment = (Payments ?? new()).Any(p => p.Counted) || !string.IsNullOrWhiteSpace(PaymentScreenshot);
                return hasPayment ? "UnderReview" : "AwaitingPayment";
            }
        }

        // The message to show the student for PaymentState
        [BsonIgnore]
        public string? PaymentMessage => PaymentState switch
        {
            "Completed" => "Payment completed. You have access to this course.",
            "Dropped" => null,
            "BalanceDue" => $"Your payment was rejected. The amount paid so far is ₹{PaidAmount:0.##}. Please pay the remaining ₹{PendingAmount:0.##} to access the course materials.",
            "RejectedFullyPaid" => $"Your payment of ₹{PaidAmount:0.##} is marked as rejected. No additional payment is needed - the Admin will review it again and get back to you.",
            "UnderReview" when ExcessAmount > 0 => "Your payment has been submitted successfully. The Admin will review and verify the payment details and get back to you.",
            "UnderReview" when PendingAmount > 0 => $"Your payment is under review and waiting for verification. ₹{PendingAmount:0.##} is still pending - you can pay the remaining balance now.",
            "UnderReview" => "Your payment is under review and waiting for verification.",
            _ => "Upload your payment screenshot to complete the purchase."
        };

        // Paid more than the course fee (for the admin to see)
        [BsonIgnore]
        public decimal ExcessAmount => Math.Max(0, PaidAmount - CourseAmount);

        // Refund of ExcessAmount, set by the admin (PUT /api/Enrollment/{id}/refund). Read RefundStatus; the saved value is internal
        [BsonElement("refundStatus")]
        [JsonIgnore]
        public string? SavedRefundStatus { get; set; }

        // None (nothing overpaid), Pending (overpaid, not refunded yet) or Completed
        [BsonIgnore]
        public string RefundStatus => LearningBackendAPI.Utils.Constants.RefundStatuses.Effective(SavedRefundStatus, ExcessAmount);

        // What was refunded and when (set when the refund is marked Completed)
        [BsonElement("refundedAmount")]
        public decimal? RefundedAmount { get; set; }

        [BsonElement("refundReference")]
        public string? RefundReference { get; set; }

        [BsonElement("refundedAt")]
        public DateTime? RefundedAt { get; set; }

        [BsonElement("refundedByAdminId")]
        public string? RefundedByAdminId { get; set; }

        // Only filled in the response of PUT /api/Enrollment/{id}/status (not stored): whether the admin's request asked for a push
        // (sendPush, true unless sent as false), and how it went - None (no push: skipped, or this status has none), Sent,
        // PartiallyFailed or Failed with pushMessage saying why
        [BsonIgnore]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public bool? SendPush { get; set; }

        [BsonIgnore]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public string? PushStatus { get; set; }

        [BsonIgnore]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public string? PushMessage { get; set; }

        [BsonElement("status")]
        public string Status { get; set; } = null!;

        [BsonElement("verifiedAt")]
        public DateTime? VerifiedAt { get; set; }

        [BsonElement("verifiedByAdminId")]
        public string? VerifiedByAdminId { get; set; }

        // Set when the admin moves the student from one batch to another (the new batch replaces the old one)
        [BsonElement("transferredFromBatchId")]
        public string? TransferredFromBatchId { get; set; }

        [BsonElement("transferredFromBatchTitle")]
        public string? TransferredFromBatchTitle { get; set; }

        [BsonElement("transferReason")]
        public string? TransferReason { get; set; }

        [BsonElement("transferredAt")]
        public DateTime? TransferredAt { get; set; }

        [BsonElement("transferredByAdminId")]
        public string? TransferredByAdminId { get; set; }

        [BsonElement("createdAt")]
        public DateTime CreatedAt { get; set; }

        [BsonElement("updatedAt")]
        public DateTime? UpdatedAt { get; set; }
    }
}
