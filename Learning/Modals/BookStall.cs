using System.Text.Json.Serialization;
using MongoDB.Bson;
using MongoDB.Bson.Serialization.Attributes;

namespace LearningBackendAPI.Models
{
    // An image stored in S3 (the key is only used to delete it)
    public class BookStallImage
    {
        [BsonElement("url")]
        public string Url { get; set; } = string.Empty;

        [BsonElement("key")]
        [JsonIgnore]
        public string Key { get; set; } = string.Empty;
    }

    /// <summary>
    /// A book in the Book Stall. Free: every student can open the file. Paid: the file opens once the admin verifies the
    /// student's payment. Sale: a printed book - the student pays, the admin verifies, processes and couriers it.
    /// </summary>
    [BsonIgnoreExtraElements]
    public class BookStallBook : Services.IContentPushResult
    {
        [BsonId]
        [BsonRepresentation(BsonType.ObjectId)]
        [JsonPropertyName("bookId")]
        public string Id { get; set; } = null!;

        [BsonElement("title")]
        public string Title { get; set; } = string.Empty;

        [BsonElement("description")]
        public string? Description { get; set; }

        // Free, Paid or Sale
        [BsonElement("bookStallType")]
        public string BookStallType { get; set; } = Utils.Constants.BookStallTypes.Free;

        // Price for Paid / Sale; 0 for Free
        [BsonElement("amount")]
        [BsonRepresentation(BsonType.Decimal128)]
        public decimal Amount { get; set; }

        // Cover image
        [BsonElement("imageUrl")]
        public string? ImageUrl { get; set; }

        [BsonElement("imageKey")]
        [JsonIgnore]
        public string? ImageKey { get; set; }

        // The book's PDF. Students only get fileUrl when they may open it (Free, or a verified order)
        [BsonElement("fileUrl")]
        public string? FileUrl { get; set; }

        [BsonElement("fileKey")]
        [JsonIgnore]
        public string? FileKey { get; set; }

        [BsonElement("fileName")]
        public string? FileName { get; set; }

        // Sale only: the front cover sample and up to 4 pages from inside the book, shown before buying
        [BsonElement("sampleFrontImageUrl")]
        public string? SampleFrontImageUrl { get; set; }

        [BsonElement("sampleFrontImageKey")]
        [JsonIgnore]
        public string? SampleFrontImageKey { get; set; }

        [BsonElement("insideBookImages")]
        public List<BookStallImage> InsideBookImages { get; set; } = new();

        // Optional place in the folder tree (see /api/Folder)
        [BsonElement("folderId")]
        public string? FolderId { get; set; }

        [BsonElement("subFolderId")]
        public string? SubFolderId { get; set; }

        // Shown first in the push body, as for the other content
        [BsonElement("moduleName")]
        public string? ModuleName { get; set; }

        [BsonElement("createdAt")]
        public DateTime CreatedAt { get; set; }

        [BsonElement("updatedAt")]
        public DateTime? UpdatedAt { get; set; }

        // ---- Response only (not stored) ----

        [BsonIgnore]
        public string? FolderName { get; set; }

        [BsonIgnore]
        public string? SubFolderName { get; set; }

        [BsonIgnore]
        public string? SubFolderPath { get; set; }

        // Students: true until they open the book (only for books added recently)
        [BsonIgnore]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public bool? IsNew { get; set; }

        // Students: whether they may open the file (Free, or their order is verified)
        [BsonIgnore]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public bool? HasAccess { get; set; }

        // Students: their latest order for this book (status, courier details), null when they have none
        [BsonIgnore]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public BookStallOrder? MyOrder { get; set; }

        // Create / update response only: whether a push was asked for and how it went
        [BsonIgnore]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public bool? SendPush { get; set; }

        [BsonIgnore]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public string? PushStatus { get; set; }

        [BsonIgnore]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public string? PushMessage { get; set; }
    }

    /// <summary>
    /// A student's order for a Paid or Sale book: the payment screenshots they uploaded, its status, and for a Sale book the
    /// delivery address and courier details. The book's title, type and price are copied in, so editing the book later never
    /// changes what was bought.
    /// </summary>
    [BsonIgnoreExtraElements]
    public class BookStallOrder : LearningBackendAPI.Services.IRefundable
    {
        [BsonId]
        [BsonRepresentation(BsonType.ObjectId)]
        [JsonPropertyName("orderId")]
        public string Id { get; set; } = null!;

        [BsonElement("userId")]
        public string UserId { get; set; } = string.Empty;

        [BsonElement("bookId")]
        public string BookId { get; set; } = string.Empty;

        [BsonElement("bookTitle")]
        public string BookTitle { get; set; } = string.Empty;

        [BsonElement("bookStallType")]
        public string BookStallType { get; set; } = string.Empty;

        // The book's price when the order was placed
        [BsonElement("amount")]
        [BsonRepresentation(BsonType.Decimal128)]
        public decimal Amount { get; set; }

        // Every payment the student uploaded, oldest first; a rejected one stays for the record with counted = false
        [BsonElement("payments")]
        public List<EnrollmentPayment> Payments { get; set; } = new();

        [BsonElement("paymentMethod")]
        public string? PaymentMethod { get; set; }

        // The latest upload, for quick display
        [BsonElement("transactionReference")]
        public string? TransactionReference { get; set; }

        [BsonElement("paymentScreenshot")]
        public string? PaymentScreenshot { get; set; }

        // Pending, Verified, Rejected; for Sale also Processing, Shipped, Delivered
        [BsonElement("status")]
        public string Status { get; set; } = Utils.Constants.BookOrderStatuses.Pending;

        // Why it was rejected (shown to the student)
        [BsonElement("rejectReason")]
        public string? RejectReason { get; set; }

        // Why the admin cancelled it (shown to the student)
        [BsonElement("cancelReason")]
        public string? CancelReason { get; set; }

        // The status as text to show, e.g. "Payment Approved" for Verified
        [BsonIgnore]
        public string StatusLabel => Utils.Constants.BookOrderStatuses.Label(Status);

        // Sale: where the book is sent (from the request, else the student's profile)
        [BsonElement("deliveryName")]
        public string? DeliveryName { get; set; }

        [BsonElement("deliveryPhone")]
        public string? DeliveryPhone { get; set; }

        [BsonElement("deliveryAddress")]
        public string? DeliveryAddress { get; set; }

        [BsonElement("deliveryPincode")]
        public string? DeliveryPincode { get; set; }

        // Sale: set by the admin when the book is shipped
        [BsonElement("courierLink")]
        public string? CourierLink { get; set; }

        [BsonElement("courierNumber")]
        public string? CourierNumber { get; set; }

        [BsonElement("verifiedAt")]
        public DateTime? VerifiedAt { get; set; }

        [BsonElement("verifiedByAdminId")]
        [JsonIgnore]
        public string? VerifiedByAdminId { get; set; }

        [BsonElement("rejectedAt")]
        public DateTime? RejectedAt { get; set; }

        [BsonElement("processingAt")]
        public DateTime? ProcessingAt { get; set; }

        [BsonElement("packedAt")]
        public DateTime? PackedAt { get; set; }

        [BsonElement("cancelledAt")]
        public DateTime? CancelledAt { get; set; }

        [BsonElement("shippedAt")]
        public DateTime? ShippedAt { get; set; }

        [BsonElement("deliveredAt")]
        public DateTime? DeliveredAt { get; set; }

        [BsonElement("createdAt")]
        public DateTime CreatedAt { get; set; }

        [BsonElement("updatedAt")]
        public DateTime? UpdatedAt { get; set; }

        // What the payments that still count add up to
        [BsonIgnore]
        public decimal PaidAmount => Payments.Where(p => p.Counted).Sum(p => p.Amount);

        // Still to pay before the admin can approve (0 once approved / in delivery), and anything paid over the price - as for a
        // course enrollment
        [BsonIgnore]
        public decimal PendingAmount => Utils.Constants.BookOrderStatuses.Unlocked.Contains(Status) ? 0 : Math.Max(0, Amount - PaidAmount);

        [BsonIgnore]
        public decimal ExcessAmount => Math.Max(0, PaidAmount - Amount);

        // Refund of ExcessAmount, set by the admin (PUT /api/BookStall/orders/{orderId}/refund) - the same as a course enrollment's.
        // Read RefundStatus; the saved value is internal
        [BsonElement("refundStatus")]
        [JsonIgnore]
        public string? SavedRefundStatus { get; set; }

        // None (nothing overpaid), Pending (overpaid, not refunded yet) or Completed
        [BsonIgnore]
        public string RefundStatus => Utils.Constants.RefundStatuses.Effective(SavedRefundStatus, ExcessAmount);

        // What was refunded, the refund's transaction reference and when (set when the refund is marked Completed)
        [BsonElement("refundedAmount")]
        [BsonRepresentation(BsonType.Decimal128)]
        public decimal? RefundedAmount { get; set; }

        [BsonElement("refundReference")]
        public string? RefundReference { get; set; }

        [BsonElement("refundedAt")]
        public DateTime? RefundedAt { get; set; }

        [BsonElement("refundedByAdminId")]
        [JsonIgnore]
        public string? RefundedByAdminId { get; set; }

        // The latest payment's amount and date (the date shown in the screenshot, else when it was uploaded)
        [BsonIgnore]
        public decimal? PaymentAmount => Payments.LastOrDefault()?.Amount;

        [BsonIgnore]
        public DateTime? PaymentDate => Payments.LastOrDefault() is { } p ? p.TransactionDate ?? p.UploadedAt : null;

        // ---- Response only ----

        // Admin lists: who placed it
        [BsonIgnore]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public string? StudentName { get; set; }

        [BsonIgnore]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public string? ApplicationNo { get; set; }

        [BsonIgnore]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public string? StudentEmail { get; set; }

        [BsonIgnore]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public string? StudentPhone { get; set; }

        // The book's cover, for order lists
        [BsonIgnore]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public string? BookImageUrl { get; set; }

        // Status update response only: how the push to the student went
        [BsonIgnore]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public bool? SendPush { get; set; }

        [BsonIgnore]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public string? PushStatus { get; set; }

        [BsonIgnore]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public string? PushMessage { get; set; }
    }
}
