using System.Security.Claims;
using LearningBackendAPI.DTOs;
using LearningBackendAPI.Helpers;
using LearningBackendAPI.Services;
using LearningBackendAPI.Utils;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace LearningBackendAPI.Controllers
{
    /// <summary>
    /// The paid "syllabusWise" quiz plan (title, description, amount) and the students' payments for it.
    /// A student with a Verified payment can open the paid quizzes whose quizType is syllabusWise.
    /// </summary>
    [ApiController]
    [Route("api/[controller]")]
    [Authorize]
    public class SyllabusWiseController : BusinessControllerBase
    {
        // A plan's image (5 MB) and PDF (20 MB) together
        private const int MaxPlanRequestSize = 30 * 1024 * 1024;

        private readonly ISyllabusWiseService _service;
        private readonly IContentViewService _contentViewService;

        public SyllabusWiseController(ISyllabusWiseService service, IContentViewService contentViewService, ResponseHelper responseHelper) : base(responseHelper)
        {
            _service = service;
            _contentViewService = contentViewService;
        }

        private string CurrentUserId => User.FindFirstValue(ClaimTypes.NameIdentifier)!;
        private bool IsAdmin => User.FindFirstValue(ClaimTypes.Role) == Constants.Roles.Admin;

        /// <summary>Every plan, with accessMonths (how long each student can use it from the day they join). Students use it to show
        /// what they are paying for: they get isNew on each plan, joinedAt and expireAt = their own joining date and the end of their access once they joined, and no plan whose access has ended or, unless they already have a payment for it, whose validTo has passed.</summary>
        [HttpGet]
        public Task<IActionResult> GetPlans() => HandleAsync(async () =>
        {
            var plans = await _service.GetPlansAsync(IsAdmin ? null : CurrentUserId);
            if (!IsAdmin)
            {
                await _contentViewService.ApplyIsNewAsync(CurrentUserId, Constants.ContentTypes.SyllabusPlan, plans,
                    p => p.Id, p => p.CreatedAt, (p, isNew) => p.IsNew = isNew);
            }
            return Ok(_responseHelper.Success(plans, "Plans retrieved successfully"));
        });

        [HttpGet("{id}")]
        public Task<IActionResult> GetPlan(string id) => HandleAsync(async () =>
            Ok(_responseHelper.Success(await _service.GetPlanAsync(id, IsAdmin ? null : CurrentUserId), "Plan retrieved successfully")));

        /// <summary>Form data: title, description?, amount, accessMonths (e.g. 3: each student's access ends 3 months after they join), validFrom?, validTo? (yyyy-MM-dd: the last day a new student can see and buy it), folderId?, image?, file?, sendPush? (true pushes the new plan to every student;
        /// the response shows sendPush, pushStatus and pushMessage) (Admin only)</summary>
        [HttpPost]
        [Authorize(Roles = Constants.Roles.Admin)]
        [Consumes("multipart/form-data")]
        [RequestSizeLimit(MaxPlanRequestSize)]
        [RequestFormLimits(MultipartBodyLengthLimit = MaxPlanRequestSize)]
        public Task<IActionResult> CreatePlan([FromForm] SyllabusWisePlanRequest request) => HandleAsync(async () =>
            Ok(_responseHelper.Success(await _service.CreatePlanAsync(request), "Plan created successfully")));

        /// <summary>Form data: title?, description?, amount?, accessMonths?, validFrom?, validTo? ("" clears a date), folderId?, image?, removeImage?, file? (PDF, max 20 MB), removeFile? -
        /// only what is sent changes (Admin only)</summary>
        [HttpPut("{id}")]
        [Authorize(Roles = Constants.Roles.Admin)]
        [Consumes("multipart/form-data")]
        [RequestSizeLimit(MaxPlanRequestSize)]
        [RequestFormLimits(MultipartBodyLengthLimit = MaxPlanRequestSize)]
        public Task<IActionResult> UpdatePlan(string id, [FromForm] SyllabusWisePlanRequest request) => HandleAsync(async () =>
            Ok(_responseHelper.Success(await _service.UpdatePlanAsync(id, request), "Plan updated successfully")));

        [HttpDelete("{id}")]
        [Authorize(Roles = Constants.Roles.Admin)]
        public Task<IActionResult> DeletePlan(string id) => HandleAsync(async () =>
        {
            await _service.DeletePlanAsync(id);
            return Ok(_responseHelper.Success<object?>(null, "Plan deleted successfully"));
        });

        /// <summary>
        /// The signed-in student uploads the screenshot of their payment (multipart/form-data: file, planId?, paymentMethod?,
        /// transactionReference?, amount, transactionDate?). No payment is taken once the student's access has ended. The student can pay in parts: each screenshot adds a payment, and the admin can only verify once they add up to the plan fee (paidAmount / pendingAmount / paymentState / paymentMessage in the response). The payment is created as Pending and the related syllabus materials stay locked until the
        /// admin sets it to Verified. If it was Rejected, upload a new screenshot to resubmit it (back to Pending). A Verified
        /// payment can't be resubmitted. planId can be left out while there is only one plan.
        /// </summary>
        [HttpPost("payment")]
        [RequestSizeLimit(5 * 1024 * 1024)]
        public Task<IActionResult> SubmitPayment([FromForm] SyllabusWisePaymentRequest request) => HandleAsync(async () =>
        {
            var payment = await _service.SubmitPaymentAsync(CurrentUserId, request);
            return Ok(_responseHelper.Success(payment, payment.PaymentMessage));
        });

        /// <summary>The signed-in student's own payments, with their status (Pending / Verified / Rejected) and screenshot. Verified ones have joinedAt, the joining date, and expireAt, the end of the student's access; those whose access has ended are left out.</summary>
        [HttpGet("payments/my")]
        public Task<IActionResult> GetMyPayments() => HandleAsync(async () =>
            Ok(_responseHelper.Success(await _service.GetMyPaymentsAsync(CurrentUserId), "Payments retrieved successfully")));

        /// <summary>Payments of every student, newest first; ?userId= narrows it to one student (Admin only).</summary>
        [HttpGet("payments")]
        [Authorize(Roles = Constants.Roles.Admin)]
        public Task<IActionResult> GetPayments([FromQuery] string? userId) => HandleAsync(async () =>
            Ok(_responseHelper.Success(await _service.GetPaymentsAsync(userId), "Payments retrieved successfully")));

        /// <summary>
        /// Download the syllabus wise payments as an Excel (.xlsx) file (Admin only): Application No, Student Name, District, Email,
        /// Phone Number, Syllabus Name, Status, Amount, Transaction Reference. Every payment is included, whatever its status.
        /// </summary>
        [HttpGet("payments/download")]
        [Authorize(Roles = Constants.Roles.Admin)]
        public Task<IActionResult> DownloadPayments() => HandleAsync(async () =>
        {
            var (content, fileName) = await _service.ExportPaymentsAsync();
            return (IActionResult)File(content, "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", fileName);
        });

        /// <summary>Body: { paymentStatus: "pending" | "verified" | "rejected", paymentId?, sendPush? } - the student is pushed on Verified / Rejected unless sendPush is false. - Rejected keeps everything paid (paymentId drops one wrong payment); Verified is refused until the payments cover the fee. The admin reviews the uploaded screenshot and verifies or rejects the payment (Admin only).</summary>
        [HttpPut("payments/{id}/status")]
        [Authorize(Roles = Constants.Roles.Admin)]
        public Task<IActionResult> UpdatePaymentStatus(string id, [FromBody] SyllabusWisePaymentStatusRequest request) => HandleAsync(async () =>
            Ok(_responseHelper.Success(await _service.UpdatePaymentStatusAsync(id, request, CurrentUserId), "Payment status updated successfully")));

        /// <summary>Admin: refund status of the excess payment - { refundStatus: "Pending" | "Completed", refundReference?, sendPush? }. Completed needs
        /// excessAmount above 0 and pushes the student "Your excess payment of ₹X for this syllabus has been successfully refunded." unless sendPush is false.</summary>
        [HttpPut("payments/{id}/refund")]
        [Authorize(Roles = Constants.Roles.Admin)]
        public Task<IActionResult> UpdateRefundStatus(string id, [FromBody] RefundStatusRequest request) => HandleAsync(async () =>
            Ok(_responseHelper.Success(await _service.UpdateRefundAsync(id, request, CurrentUserId), "Refund status updated successfully")));

        /// <summary>
        /// Admin: delete several syllabus plans in one call (body: { "ids": [...] }, up to 100). Each id is deleted on its own with the
        /// same rules as DELETE /{id}, so some can succeed while others fail - see "deleted" and "failed" in the response.
        /// </summary>
        [HttpPost("bulk-delete")]
        [Authorize(Roles = Constants.Roles.Admin)]
        public Task<IActionResult> BulkDelete([FromBody] BulkDeleteRequest request) =>
            this.BulkDeleteAsync(_responseHelper, request, id => _service.DeletePlanAsync(id), "syllabus plan");
    }
}
