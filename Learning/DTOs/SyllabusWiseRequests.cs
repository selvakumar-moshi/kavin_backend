using System.ComponentModel.DataAnnotations;
using LearningBackendAPI.Models;

namespace LearningBackendAPI.DTOs
{
    public class SyllabusWisePlanRequest
    {
        public string? Title { get; set; }
        public string? Description { get; set; }
        public decimal? Amount { get; set; }
        // A folder or sub folder id from GET /api/Folder: one price for it and everything nested below it.
        // Leave it empty for a plan that covers every syllabusWise quiz. On update, send "" to clear it.
        public string? FolderId { get; set; }
        // Optional image shown in the mobile app: JPG, PNG or WEBP, max 5 MB. On update a new image replaces the current one
        public IFormFile? Image { get; set; }
        // Update only: true removes the current image (ignored when a new Image is sent)
        public bool? RemoveImage { get; set; }
        // Optional PDF for the plan (e.g. the syllabus document), max 20 MB. On update a new file replaces the current one
        public IFormFile? File { get; set; }
        // Update only: true removes the current file (ignored when a new File is sent)
        public bool? RemoveFile { get; set; }
        // How many months each student can use the plan, counted from their own joining date (e.g. 3 or 6). Required on create
        public int? AccessMonths { get; set; }
        // Optional, "yyyy-MM-dd": after validTo new students no longer see or buy the plan. On update, send "" to clear them
        [DisplayFormat(ConvertEmptyStringToNull = false)]
        public string? ValidFrom { get; set; }
        [DisplayFormat(ConvertEmptyStringToNull = false)]
        public string? ValidTo { get; set; }
        // Create only: true pushes "new syllabus wise plan" to every student. Left out means no push
        public bool? SendPush { get; set; }
    }

    // POST /api/SyllabusWise/payment (multipart/form-data) - the student uploads the screenshot of their payment.
    // The payment is always created as Pending; only the admin can verify or reject it.
    public class SyllabusWisePaymentRequest
    {
        // Optional when exactly one plan exists
        public string? PlanId { get; set; }
        // GPay / PhonePe / UPI screenshot (JPG, PNG or WEBP, up to 5 MB)
        public IFormFile? File { get; set; }
        public string? PaymentMethod { get; set; }
        // Required: the UPI transaction ID / UTR shown in the payment app (6-35 letters or digits). An ID already used for another payment is refused.
        public string? TransactionReference { get; set; }
        // Required: the amount shown in this screenshot (read with ML Kit). A student paying in parts uploads one screenshot per
        // payment; the admin can only verify once the amounts add up to the plan's fee.
        public decimal? Amount { get; set; }
        // The date and time shown in the screenshot (send an ISO time, with an offset such as +05:30 if you have it)
        public DateTime? TransactionDate { get; set; }
    }

    // PUT /api/SyllabusWise/payments/{id}/status - admin
    public class SyllabusWisePaymentStatusRequest
    {
        public string? PaymentStatus { get; set; }
        // Rejected only: a payment to drop because it is wrong (a paymentId from the payment's payments list). Left out, every
        // payment keeps counting and the student pays the pending balance.
        public string? PaymentId { get; set; }
        // Push the student the result (Verified / Rejected). Left out means send; false turns it off.
        public bool? SendPush { get; set; }
    }

    public class SyllabusWisePaymentDto
    {
        public string PaymentId { get; set; } = string.Empty;
        public string UserId { get; set; } = string.Empty;
        public string PlanId { get; set; } = string.Empty;
        public string PlanTitle { get; set; } = string.Empty;
        public string? FolderId { get; set; }
        // The plan's fee
        public decimal Amount { get; set; }
        public decimal PaidAmount { get; set; }
        public decimal PendingAmount { get; set; }
        public decimal ExcessAmount { get; set; }
        // Refund of the excess: None, Pending or Completed, and what was refunded when it was completed
        public string RefundStatus { get; set; } = string.Empty;
        public decimal? RefundedAmount { get; set; }
        public string? RefundReference { get; set; }
        public DateTime? RefundedAt { get; set; }
        // UnderReview, BalanceDue, RejectedFullyPaid or Completed, and the message to show the student for it
        public string PaymentState { get; set; } = string.Empty;
        public string PaymentMessage { get; set; } = string.Empty;
        // Every payment the student submitted, oldest first, including rejected ones (counted = false)
        public List<EnrollmentPayment> Payments { get; set; } = new();
        public string? PaymentMethod { get; set; }
        public string? TransactionReference { get; set; }
        public string? PaymentScreenshot { get; set; }
        public string PaymentStatus { get; set; } = string.Empty;
        public DateTime? VerifiedAt { get; set; }
        // The student's joining date: when the payment was verified (empty until then)
        public DateTime? JoinedAt { get; set; }
        // When this student's access ends (empty = not verified yet, or it never ends), and whether it has
        public DateTime? ExpireAt { get; set; }
        public bool IsExpired { get; set; }
        public DateTime CreatedAt { get; set; }

        // Only filled in the response of PUT /api/SyllabusWise/payments/{id}/status: whether a push was asked for, and how it went
        // (None, Sent, PartiallyFailed or Failed; pushMessage says why)
        [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
        public bool? SendPush { get; set; }

        [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
        public string? PushStatus { get; set; }

        [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
        public string? PushMessage { get; set; }
    }
}
