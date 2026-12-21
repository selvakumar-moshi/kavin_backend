using System.Security.Claims;
using LearningBackendAPI.DTOs;
using LearningBackendAPI.Helpers;
using LearningBackendAPI.Models;
using LearningBackendAPI.Services;
using LearningBackendAPI.Utils;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace LearningBackendAPI.Controllers
{
    /// <summary>
    /// Book Stall. Free books: every student can open the file. Paid books: the student uploads a payment screenshot and the file
    /// opens once the admin verifies it. Sale books: printed books - the student pays, the admin verifies, processes and ships it
    /// with courier details the student can track. Only the admin creates books and changes order statuses; a student sees only
    /// their own orders.
    /// </summary>
    [ApiController]
    [Route("api/[controller]")]
    [Authorize]
    public class BookStallController : BusinessControllerBase
    {
        private const int MaxBookRequestSize = 120 * 1024 * 1024;  // PDF (50 MB) + cover, front and 10 inside images (5 MB each)

        private readonly IBookStallService _service;
        private readonly IContentViewService _contentViewService;
        private readonly IContentPushService _contentPushService;

        public BookStallController(IBookStallService service, ResponseHelper responseHelper, IContentViewService contentViewService,
            IContentPushService contentPushService) : base(responseHelper)
        {
            _service = service;
            _contentViewService = contentViewService;
            _contentPushService = contentPushService;
        }

        private string CurrentUserId => User.FindFirstValue(ClaimTypes.NameIdentifier)!;
        private bool IsAdmin => User.FindFirstValue(ClaimTypes.Role) == Constants.Roles.Admin;

        // Students: the "(New)" badge on each book they haven't opened yet
        private async Task<PagedResult<BookStallBook>> WithIsNewAsync(PagedResult<BookStallBook> page)
        {
            if (!IsAdmin)
            {
                await _contentViewService.ApplyIsNewAsync(CurrentUserId, Constants.ContentTypes.BookStall, page.Items,
                    b => b.Id, b => b.CreatedAt, (b, isNew) => b.IsNew = isNew);
            }
            return page;
        }

        // ------------------------------------------------------------ Books

        /// <summary>
        /// Admin. Form data: title, description?, bookStallType (Free | Paid | Sale), amount (Paid / Sale), folderId?, subFolderId?,
        /// image?, file (PDF; required for Free / Paid), moduleName?, sendPush?; Paid / Sale: sampleFrontImage?, insideBookImage (up to 10)
        /// </summary>
        [HttpPost]
        [Authorize(Roles = Constants.Roles.Admin)]
        [RequestSizeLimit(MaxBookRequestSize)]
        [RequestFormLimits(MultipartBodyLengthLimit = MaxBookRequestSize)]
        public Task<IActionResult> Create([FromForm] BookStallRequest request) => HandleAsync(async () =>
        {
            var book = await _service.CreateBookAsync(request);
            await _contentPushService.SendIfRequestedAsync(book, ContentPushTargets.For(book), request.SendPush, isUpdate: false);
            return Ok(_responseHelper.Success(book, "Book created successfully"));
        });

        /// <summary>
        /// Admin. Form data, only what is sent changes: the fields of create, plus removeImage, removeFile, removeSampleFrontImage,
        /// removeInsideBookImages (URLs), removeAllInsideBookImages. New insideBookImage files are added to the ones kept.
        /// </summary>
        [HttpPut("{id}")]
        [Authorize(Roles = Constants.Roles.Admin)]
        [RequestSizeLimit(MaxBookRequestSize)]
        [RequestFormLimits(MultipartBodyLengthLimit = MaxBookRequestSize)]
        public Task<IActionResult> Update(string id, [FromForm] BookStallRequest request) => HandleAsync(async () =>
        {
            var book = await _service.UpdateBookAsync(id, request);
            await _contentPushService.SendIfRequestedAsync(book, ContentPushTargets.For(book), request.SendPush, isUpdate: true);
            return Ok(_responseHelper.Success(book, "Book updated successfully"));
        });

        [HttpDelete("{id}")]
        [Authorize(Roles = Constants.Roles.Admin)]
        public Task<IActionResult> Delete(string id) => HandleAsync(async () =>
        {
            await _service.DeleteBookAsync(id);
            return Ok(_responseHelper.Success<object?>(null, "Book deleted successfully"));
        });

        /// <summary>
        /// List books, newest first. Body: { searchTerm, bookStallType, folderId, subFolderId, pageNumber, pageSize }.
        /// Students get every book, with hasAccess, isNew and myOrder; fileUrl only when hasAccess is true.
        /// </summary>
        [HttpPost("search")]
        public Task<IActionResult> Search([FromBody] BookStallSearchRequest? request) => HandleAsync(async () =>
            Ok(_responseHelper.Success(await WithIsNewAsync(await _service.SearchBooksAsync(CurrentUserId, IsAdmin, request)), "Books retrieved successfully")));

        [HttpGet]
        public Task<IActionResult> GetAll([FromQuery] BookStallSearchRequest? request) => HandleAsync(async () =>
            Ok(_responseHelper.Success(await WithIsNewAsync(await _service.SearchBooksAsync(CurrentUserId, IsAdmin, request)), "Books retrieved successfully")));

        // ------------------------------------------------------------ Orders
        // (declared before "{id}" so "orders" is never read as a book id)

        /// <summary>Student: their own orders, newest first, with status and courier details.</summary>
        [HttpGet("orders/me")]
        public Task<IActionResult> MyOrders() => HandleAsync(async () =>
            Ok(_responseHelper.Success(await _service.GetMyOrdersAsync(CurrentUserId), "Orders retrieved successfully")));

        /// <summary>Admin: every order. Body: { searchTerm, status, bookStallType, bookId, userId, pageNumber, pageSize }</summary>
        [HttpPost("orders/search")]
        [Authorize(Roles = Constants.Roles.Admin)]
        public Task<IActionResult> SearchOrders([FromBody] BookStallOrderSearchRequest? request) => HandleAsync(async () =>
            Ok(_responseHelper.Success(await _service.SearchOrdersAsync(request), "Orders retrieved successfully")));

        /// <summary>Admin: any order. Student: only their own.</summary>
        [HttpGet("orders/{orderId}")]
        public Task<IActionResult> GetOrder(string orderId) => HandleAsync(async () =>
            Ok(_responseHelper.Success(await _service.GetOrderAsync(orderId, CurrentUserId, IsAdmin), "Order retrieved successfully")));

        /// <summary>
        /// Admin only. Body: { status, rejectReason?, cancelReason?, courierLink?, courierNumber?, sendPush? }.
        /// Paid: Pending | Verified | Rejected | Cancelled. Sale, one step at a time: Verified (or Rejected) -> Packed -> Shipped (needs courierLink
        /// or courierNumber); Rejected / Cancelled until it ships. Delivered is set only by the student (PUT orders/{orderId}/delivered).
        /// The student gets a push for each change unless sendPush is false.
        /// </summary>
        [HttpPut("orders/{orderId}/status")]
        [Authorize(Roles = Constants.Roles.Admin)]
        public Task<IActionResult> UpdateOrderStatus(string orderId, [FromBody] BookStallOrderStatusRequest request) => HandleAsync(async () =>
            Ok(_responseHelper.Success(await _service.UpdateOrderStatusAsync(orderId, request, CurrentUserId), "Order status updated successfully")));

        /// <summary>
        /// Admin: refund of the order's excess payment - { refundStatus: "Pending" | "Completed", refundReference?, sendPush? }, the same
        /// body as PUT /api/Enrollment/{id}/refund. Completed needs excessAmount above 0, records refundedAmount / refundReference /
        /// refundedAt, and pushes the student unless sendPush is false. Pending undoes it (no push).
        /// </summary>
        [HttpPut("orders/{orderId}/refund")]
        [Authorize(Roles = Constants.Roles.Admin)]
        public Task<IActionResult> UpdateOrderRefund(string orderId, [FromBody] RefundStatusRequest request) => HandleAsync(async () =>
            Ok(_responseHelper.Success(await _service.UpdateOrderRefundAsync(orderId, request, CurrentUserId), "Refund status updated successfully")));

        /// <summary>
        /// Student only: confirm a shipped Sale order has arrived (Shipped -> Delivered). The admin can't set Delivered.
        /// </summary>
        [HttpPut("orders/{orderId}/delivered")]
        [Authorize(Roles = Constants.Roles.User)]
        public Task<IActionResult> ConfirmDelivery(string orderId) => HandleAsync(async () =>
            Ok(_responseHelper.Success(await _service.ConfirmDeliveryAsync(orderId, CurrentUserId), "Thank you - delivery confirmed")));

        /// <summary>
        /// Student: pay for a Paid or Sale book. Form data: file (payment screenshot), transactionReference, amount, transactionDate?,
        /// paymentMethod?; Sale also deliveryName?, deliveryPhone?, deliveryAddress?, deliveryPincode? (default: the student's profile).
        /// After a rejection, the same call uploads a new payment.
        /// </summary>
        [HttpPost("{id}/order")]
        [Authorize(Roles = Constants.Roles.User)]
        [RequestSizeLimit(6 * 1024 * 1024)]
        public Task<IActionResult> PlaceOrder(string id, [FromForm] BookStallOrderRequest request) => HandleAsync(async () =>
            Ok(_responseHelper.Success(await _service.PlaceOrderAsync(CurrentUserId, id, request),
                "Payment uploaded successfully. It will be verified by the Admin.")));

        // ------------------------------------------------------------ One book

        [HttpGet("{id}")]
        public Task<IActionResult> GetById(string id) => HandleAsync(async () =>
        {
            var book = await _service.GetBookAsync(id, CurrentUserId, IsAdmin);
            if (!IsAdmin)
            {
                // Opening it clears its "(New)" badge for this student
                await _contentViewService.TryMarkViewedAsync(CurrentUserId, Constants.ContentTypes.BookStall, book.Id);
                book.IsNew = false;
            }
            return Ok(_responseHelper.Success(book, "Book retrieved successfully"));
        });
    }
}
