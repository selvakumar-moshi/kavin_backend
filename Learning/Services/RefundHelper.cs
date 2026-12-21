using LearningBackendAPI.DTOs;
using LearningBackendAPI.Utils;

namespace LearningBackendAPI.Services
{
    // A purchase whose excess payment the admin can refund: a batch enrollment, a syllabus wise payment or a Book Stall order
    public interface IRefundable
    {
        decimal ExcessAmount { get; }
        string? SavedRefundStatus { get; set; }
        string RefundStatus { get; }
        decimal? RefundedAmount { get; set; }
        string? RefundReference { get; set; }
        DateTime? RefundedAt { get; set; }
        string? RefundedByAdminId { get; set; }
    }

    public static class RefundHelper
    {
        private const int MaxReferenceLength = 100;

        /// <summary>Applies the admin's refund status. Returns true when the refund was just marked Completed (the student gets a push).</summary>
        public static bool Apply(IRefundable item, RefundStatusRequest? request, string? adminUserId)
        {
            var status = Constants.RefundStatuses.Normalize(request?.RefundStatus)
                ?? throw new InvalidOperationException("refundStatus must be Pending or Completed");

            if (status == Constants.RefundStatuses.Completed)
            {
                if (item.RefundStatus == Constants.RefundStatuses.Completed)
                {
                    throw new InvalidOperationException("This refund is already marked as Completed");
                }
                if (item.ExcessAmount <= 0)
                {
                    throw new InvalidOperationException("There is no excess payment to refund");
                }
                var reference = request?.RefundReference?.Trim();
                if (reference?.Length > MaxReferenceLength)
                {
                    throw new InvalidOperationException($"refundReference must not exceed {MaxReferenceLength} characters");
                }

                item.SavedRefundStatus = Constants.RefundStatuses.Completed;
                // The excess as it stands now is what was refunded
                item.RefundedAmount = item.ExcessAmount;
                item.RefundReference = string.IsNullOrEmpty(reference) ? null : reference;
                item.RefundedAt = DateTime.UtcNow;
                item.RefundedByAdminId = adminUserId;
                return true;
            }

            // Back to Pending (e.g. marked Completed by mistake): the refund record is cleared, and no push is sent
            item.SavedRefundStatus = null;
            item.RefundedAmount = null;
            item.RefundReference = null;
            item.RefundedAt = null;
            item.RefundedByAdminId = null;
            return false;
        }

        // "₹500" / "₹499.50"
        public static string Rupees(decimal amount) => $"₹{amount:0.##}";
    }
}
