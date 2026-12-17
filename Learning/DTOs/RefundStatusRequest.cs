namespace LearningBackendAPI.DTOs
{
    // PUT /api/Enrollment/{id}/refund and PUT /api/SyllabusWise/payments/{id}/refund - admin
    public class RefundStatusRequest
    {
        // "Pending" or "Completed". Completed needs an excess payment (excessAmount above 0)
        public string? RefundStatus { get; set; }
        // Optional: the refund's UPI / bank transaction reference, kept for the record
        public string? RefundReference { get; set; }
        // Completed pushes the student unless this is false
        public bool? SendPush { get; set; }
    }
}
