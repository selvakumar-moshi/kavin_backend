namespace LearningBackendAPI.DTOs
{
    // POST /api/BookStall and PUT /api/BookStall/{id} (form data, admin). Update: only what is sent changes
    public class BookStallRequest
    {
        public string? Title { get; set; }
        public string? Description { get; set; }
        // Free, Paid or Sale. Every field is optional; no type on create = Free
        public string? BookStallType { get; set; }
        // Price for Paid and Sale (above 0 when sent); ignored for Free. A book without a price can't be ordered yet
        public decimal? Amount { get; set; }
        // Optional place in the folder tree. Update: send folderId "" to take it out of the folder
        public string? FolderId { get; set; }
        public string? SubFolderId { get; set; }

        // Cover image (JPG / PNG / WEBP, max 5 MB). removeImage: true deletes it
        public IFormFile? Image { get; set; }
        public bool? RemoveImage { get; set; }

        // The book's PDF (max 50 MB), optional. removeFile: true deletes it
        public IFormFile? File { get; set; }
        public bool? RemoveFile { get; set; }

        // Paid and Sale books: front cover sample and up to 10 inside-page images (each JPG / PNG / WEBP, max 5 MB).
        // On update, new insideBookImage files are added to the ones already there (10 at most in all);
        // removeInsideBookImages lists the URLs to delete first, or send removeAllInsideBookImages: true
        public IFormFile? SampleFrontImage { get; set; }
        public bool? RemoveSampleFrontImage { get; set; }
        public List<IFormFile>? InsideBookImage { get; set; }
        public List<string>? RemoveInsideBookImages { get; set; }
        public bool? RemoveAllInsideBookImages { get; set; }

        // Module name shown first in the push body (optional). Update: "" clears it
        public string? ModuleName { get; set; }
        // true sends a push to every student: "New Book Added" on create, "Book Updated" on update
        public bool? SendPush { get; set; }
    }

    // POST /api/BookStall/search (also GET with the same query-string fields)
    public class BookStallSearchRequest
    {
        public string? SearchTerm { get; set; }
        // Free, Paid or Sale; left out = all
        public string? BookStallType { get; set; }
        public string? FolderId { get; set; }
        // A sub folder also matches books filed below it
        public string? SubFolderId { get; set; }
        public int PageNumber { get; set; } = 1;
        public int PageSize { get; set; } = 10;
    }

    // POST /api/BookStall/{bookId}/order (form data, student): pay for a Paid or Sale book
    public class BookStallOrderRequest
    {
        // Payment screenshot (JPG / PNG / WEBP, max 5 MB)
        public IFormFile? File { get; set; }
        // UPI transaction ID / UTR shown in the screenshot (6-35 letters or digits)
        public string? TransactionReference { get; set; }
        // Amount shown in the screenshot
        public decimal? Amount { get; set; }
        public DateTime? TransactionDate { get; set; }
        public string? PaymentMethod { get; set; }

        // Sale only: where to send the book. Left out = the name, phone, address and pincode on the student's profile
        public string? DeliveryName { get; set; }
        public string? DeliveryPhone { get; set; }
        public string? DeliveryAddress { get; set; }
        public string? DeliveryPincode { get; set; }
    }

    // POST /api/BookStall/orders/search (admin)
    public class BookStallOrderSearchRequest
    {
        // Searches the book title, student name, application no., email, phone and transaction ID
        public string? SearchTerm { get; set; }
        // Pending, Verified, Rejected, Processing, Shipped, Delivered; left out = all
        public string? Status { get; set; }
        // Paid or Sale; left out = both
        public string? BookStallType { get; set; }
        public string? BookId { get; set; }
        public string? UserId { get; set; }
        public int PageNumber { get; set; } = 1;
        public int PageSize { get; set; } = 10;
    }

    // PUT /api/BookStall/orders/{id}/status (admin)
    public class BookStallOrderStatusRequest
    {
        // Paid: Pending, Verified, Rejected, Cancelled. Sale: also Processing, Packed, Shipped, Delivered.
        // The labels are accepted too: "Pending Payment Verification", "Payment Approved", "Payment Rejected"
        public string? Status { get; set; }
        // Shown to the student when the payment is rejected
        public string? RejectReason { get; set; }
        // Shown to the student when the order is cancelled
        public string? CancelReason { get; set; }
        // Sale: courier tracking URL and tracking number. At least one is needed to mark it Shipped; they can be corrected later
        public string? CourierLink { get; set; }
        public string? CourierNumber { get; set; }
        // The student gets a push for every status change unless this is false
        public bool? SendPush { get; set; }
    }
}
