using LearningBackendAPI.DTOs;
using LearningBackendAPI.Models;

namespace LearningBackendAPI.Services
{
    public interface ISyllabusWiseService
    {
        /// <summary>studentId: null for the admin. A student never gets a plan that is over for them, and expireAt is the end of their own access.</summary>
        Task<List<SyllabusWisePlan>> GetPlansAsync(string? studentId = null);
        Task<SyllabusWisePlan> GetPlanAsync(string id, string? studentId = null);
        Task<SyllabusWisePlan> CreatePlanAsync(SyllabusWisePlanRequest request);
        Task<SyllabusWisePlan> UpdatePlanAsync(string id, SyllabusWisePlanRequest request);
        Task DeletePlanAsync(string id);

        /// <summary>The signed-in student uploads a payment screenshot: Pending until the admin verifies or rejects it.</summary>
        Task<SyllabusWisePaymentDto> SubmitPaymentAsync(string userId, SyllabusWisePaymentRequest request);
        /// <summary>The folders (with everything nested below) the student's verified payments unlock.</summary>
        Task<SyllabusAccess> GetAccessAsync(string userId);
        Task<List<SyllabusWisePaymentDto>> GetPaymentsAsync(string? userId);
        /// <summary>The student's own payments, without those whose access has ended.</summary>
        Task<List<SyllabusWisePaymentDto>> GetMyPaymentsAsync(string userId);
        /// <summary>Every payment as an Excel file with the student's details.</summary>
        Task<(byte[] Content, string FileName)> ExportPaymentsAsync();
        Task<SyllabusWisePaymentDto> UpdatePaymentStatusAsync(string id, SyllabusWisePaymentStatusRequest request, string? adminUserId = null);
        /// <summary>Admin: refund status of the excess payment (Pending / Completed); Completed pushes the student unless sendPush is false.</summary>
        Task<SyllabusWisePaymentDto> UpdateRefundAsync(string id, RefundStatusRequest request, string? adminUserId);
    }
}
