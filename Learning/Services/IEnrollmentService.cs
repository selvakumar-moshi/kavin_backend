using LearningBackendAPI.Models;

namespace LearningBackendAPI.Services
{
    public interface IEnrollmentService
    {
        Task<List<Enrollment>> GetAllEnrollmentsAsync();
        Task<List<Enrollment>> GetEnrollmentsByUserIdAsync(string userId);
        Task<Enrollment> GetEnrollmentByIdAsync(string id);
        Task<Enrollment> UpdateStatusAsync(string id, string status, string? paymentMethod, string? transactionReference, string adminUserId, string? paymentId = null, bool? sendPush = null);
        /// <summary>Admin: refund status of the excess payment (Pending / Completed); Completed pushes the student unless sendPush is false.</summary>
        Task<Enrollment> UpdateRefundAsync(string id, DTOs.RefundStatusRequest request, string? adminUserId);
        Task<Enrollment> EnrollAsync(string userId, string? courseId, string? batchId);
        Task<Enrollment> UploadPaymentAttachmentAsync(string id, string userId, IFormFile file, string? transactionId, decimal? amount, DateTime? transactionDate);
        Task<(byte[] Content, string FileName)> ExportCourseEnrollmentsAsync(string courseId);
    }
}
