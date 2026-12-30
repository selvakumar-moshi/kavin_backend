using MongoDB.Bson;
using MongoDB.Bson.Serialization.Attributes;

namespace LearningBackendAPI.Models
{
    // What a student buys to unlock the paid "syllabusWise" quizzes (managed by the admin)
    [BsonIgnoreExtraElements]
    public class SyllabusWisePlan
    {
        [BsonId]
        [BsonRepresentation(BsonType.ObjectId)]
        public string Id { get; set; } = string.Empty;

        [BsonElement("title")]
        public string Title { get; set; } = string.Empty;

        [BsonElement("description")]
        public string? Description { get; set; }

        [BsonElement("amount")]
        [BsonRepresentation(BsonType.Decimal128)]
        public decimal Amount { get; set; }

        // A folder or sub folder (any level) from GET /api/Folder: the plan covers it and everything nested below it.
        // Empty means the plan covers every syllabusWise quiz.
        [BsonElement("folderId")]
        public string? FolderId { get; set; }

        // Looked up on read, so a renamed folder shows its new name
        [BsonIgnore]
        public string? FolderName { get; set; }

        // Optional image for the mobile app (uploaded to S3); ImageKey is only for replacing / deleting it
        [BsonElement("imageUrl")]
        public string? ImageUrl { get; set; }

        [BsonElement("imageKey")]
        [System.Text.Json.Serialization.JsonIgnore]
        public string? ImageKey { get; set; }

        // Optional PDF (e.g. the syllabus document) uploaded to S3, with its original name; FileKey is only for replacing / deleting it
        [BsonElement("fileUrl")]
        public string? FileUrl { get; set; }

        [BsonElement("fileName")]
        public string? FileName { get; set; }

        [BsonElement("fileKey")]
        [System.Text.Json.Serialization.JsonIgnore]
        public string? FileKey { get; set; }

        // How many months a student can use the plan, counted from the day they join. Without it their access never ends
        [BsonElement("accessMonths")]
        public int? AccessMonths { get; set; }

        // Optional calendar days, "yyyy-MM-dd". validTo is the last day a new student can see and buy the plan; without it there is no
        // last day. It never shortens the access of a student who joined. validFrom is only kept for the admin's form.
        [BsonElement("validFrom")]
        public string? ValidFrom { get; set; }

        [BsonElement("validTo")]
        public string? ValidTo { get; set; }

        // Filled on read (not stored): validTo has passed
        [BsonIgnore]
        public bool IsClosed { get; set; }

        // Saved only on plans from before accessMonths existed: one fixed end for every student, until the admin sets accessMonths.
        // For a student who joined, it is filled on read with the end of their own access.
        [BsonElement("expireAt")]
        public DateTime? ExpireAt { get; set; }

        [BsonIgnore]
        public bool IsExpired => ExpireAt.HasValue && DateTime.UtcNow >= ExpireAt.Value;

        // Filled on read (not stored) for a student who joined: the day their access started
        [BsonIgnore]
        [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
        public DateTime? JoinedAt { get; set; }

        [BsonElement("createdAt")]
        public DateTime CreatedAt { get; set; }

        [BsonElement("updatedAt")]
        public DateTime? UpdatedAt { get; set; }

        // Students only, filled on read (not stored): true until this student opens it (the "(New)" badge). Left out for admins.
        [BsonIgnore]
        [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
        public bool? IsNew { get; set; }

        // Only filled in the response of create (not stored): whether sendPush was true, and how the push went - None (not sent),
        // Sent, PartiallyFailed or Failed with pushMessage saying why
        [BsonIgnore]
        [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
        public bool? SendPush { get; set; }

        [BsonIgnore]
        [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
        public string? PushStatus { get; set; }

        [BsonIgnore]
        [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
        public string? PushMessage { get; set; }
    }

    // A student's payment for a plan. One record per student and plan - sending it again updates it.
    [BsonIgnoreExtraElements]
    public class SyllabusWisePayment : LearningBackendAPI.Services.IRefundable
    {
        [BsonId]
        [BsonRepresentation(BsonType.ObjectId)]
        public string Id { get; set; } = string.Empty;

        [BsonElement("userId")]
        public string UserId { get; set; } = string.Empty;

        [BsonElement("planId")]
        public string PlanId { get; set; } = string.Empty;

        // Copied from the plan when the payment is made, so later plan edits don't rewrite what was paid
        [BsonElement("planTitle")]
        public string PlanTitle { get; set; } = string.Empty;

        [BsonElement("amount")]
        [BsonRepresentation(BsonType.Decimal128)]
        public decimal Amount { get; set; }

        // The folder the plan covered when it was paid for (empty = every syllabusWise quiz)
        [BsonElement("folderId")]
        public string? FolderId { get; set; }

        [BsonElement("paymentMethod")]
        public string? PaymentMethod { get; set; }

        [BsonElement("transactionReference")]
        public string? TransactionReference { get; set; }

        // The screenshot the student uploaded (stored under coaching/payment/syllabus); the admin reviews it
        [BsonElement("paymentScreenshot")]
        public string? PaymentScreenshot { get; set; }

        [BsonElement("paymentScreenshotKey")]
        public string? PaymentScreenshotKey { get; set; }

        // When the student uploaded the screenshot (the latest upload, if it was re-submitted)
        [BsonElement("paymentUploadedAt")]
        public DateTime? PaymentUploadedAt { get; set; }

        // Every screenshot the student uploaded (they can pay in parts), each with the amount and date they sent.
        // The fields above hold the latest one; Amount is the plan's fee.
        [BsonElement("payments")]
        public List<EnrollmentPayment> Payments { get; set; } = new();

        // What the student says they paid (the admin checks it against the screenshots); only payments that still count.
        // A Verified payment from before payments were listed counts as fully paid.
        [BsonIgnore]
        public decimal PaidAmount => (Payments ?? new()).Count == 0 && PaymentStatus == LearningBackendAPI.Utils.Constants.PaymentStatuses.Verified
            ? Amount
            : (Payments ?? new()).Where(p => p.Counted).Sum(p => p.Amount);

        // Still to pay before the admin can verify; 0 once verified
        [BsonIgnore]
        public decimal PendingAmount => PaymentStatus == LearningBackendAPI.Utils.Constants.PaymentStatuses.Verified ? 0 : Math.Max(0, Amount - PaidAmount);

        // Paid more than the plan's fee (for the admin to see)
        [BsonIgnore]
        public decimal ExcessAmount => Math.Max(0, PaidAmount - Amount);

        // Refund of ExcessAmount, set by the admin (PUT /api/SyllabusWise/payments/{id}/refund)
        [BsonElement("refundStatus")]
        public string? SavedRefundStatus { get; set; }

        // None (nothing overpaid), Pending (overpaid, not refunded yet) or Completed
        [BsonIgnore]
        public string RefundStatus => LearningBackendAPI.Utils.Constants.RefundStatuses.Effective(SavedRefundStatus, ExcessAmount);

        [BsonElement("refundedAmount")]
        public decimal? RefundedAmount { get; set; }

        [BsonElement("refundReference")]
        public string? RefundReference { get; set; }

        [BsonElement("refundedAt")]
        public DateTime? RefundedAt { get; set; }

        [BsonElement("refundedByAdminId")]
        public string? RefundedByAdminId { get; set; }

        // For the mobile app: UnderReview, BalanceDue (rejected, balance left), RejectedFullyPaid (rejected, nothing left to pay) or Completed
        [BsonIgnore]
        public string PaymentState
        {
            get
            {
                if (PaymentStatus == LearningBackendAPI.Utils.Constants.PaymentStatuses.Verified) return "Completed";
                if (PaymentStatus == LearningBackendAPI.Utils.Constants.PaymentStatuses.Rejected)
                    return PendingAmount > 0 ? "BalanceDue" : "RejectedFullyPaid";
                return "UnderReview";
            }
        }

        // The message to show the student for PaymentState
        [BsonIgnore]
        public string PaymentMessage => PaymentState switch
        {
            "Completed" => "Payment completed. Your syllabus materials are unlocked.",
            "BalanceDue" => $"Your payment was rejected. The amount paid so far is \u20b9{PaidAmount:0.##}. Please pay the remaining \u20b9{PendingAmount:0.##} to unlock the syllabus materials.",
            "RejectedFullyPaid" => $"Your payment of \u20b9{PaidAmount:0.##} is marked as rejected. No additional payment is needed - the Admin will review it again and get back to you.",
            _ when ExcessAmount > 0 => "Your payment has been submitted successfully. The Admin will review and verify the payment details and get back to you.",
            _ when PendingAmount > 0 => $"Your payment is under review and waiting for verification. \u20b9{PendingAmount:0.##} is still pending - you can pay the remaining balance now.",
            _ => "Your payment is under review and waiting for verification."
        };

        // The plan's accessMonths when the student joined, so a later change of the plan doesn't shorten what they paid for
        [BsonElement("accessMonths")]
        public int? AccessMonths { get; set; }

        // Filled on read (not stored): when this student's access ends (UTC). Empty until the payment is verified, and when it never ends
        [BsonIgnore]
        public DateTime? ExpireAt { get; set; }

        [BsonIgnore]
        public bool IsExpired => ExpireAt.HasValue && DateTime.UtcNow >= ExpireAt.Value;

        // The joining date, captured when the payment is verified: nothing is open before that. Empty until then
        [BsonIgnore]
        public DateTime? JoinedAt => PaymentStatus == LearningBackendAPI.Utils.Constants.PaymentStatuses.Verified
            ? DateTime.SpecifyKind(VerifiedAt ?? CreatedAt, DateTimeKind.Utc)
            : null;

        // The joining date plus the months: the same day and time, on the institute's calendar. A payment without its own months (joined before they existed) uses those of the plan.
        public DateTime? AccessEnd(int? planMonths, DateTime? planExpireAt, TimeZoneInfo zone)
        {
            if ((AccessMonths ?? planMonths) is not int months)
            {
                return planExpireAt;
            }
            return JoinedAt is DateTime joined
                ? TimeZoneInfo.ConvertTimeToUtc(TimeZoneInfo.ConvertTimeFromUtc(joined, zone).AddMonths(months), zone)
                : null;
        }

        [BsonElement("paymentStatus")]
        public string PaymentStatus { get; set; } = string.Empty;

        [BsonElement("verifiedByAdminId")]
        public string? VerifiedByAdminId { get; set; }

        [BsonElement("verifiedAt")]
        public DateTime? VerifiedAt { get; set; }

        [BsonElement("createdAt")]
        public DateTime CreatedAt { get; set; }

        [BsonElement("updatedAt")]
        public DateTime? UpdatedAt { get; set; }
    }
}
