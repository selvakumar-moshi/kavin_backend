using LearningBackendAPI.DTOs;
using LearningBackendAPI.Models;
using LearningBackendAPI.Repositories;
using LearningBackendAPI.Utils;

namespace LearningBackendAPI.Services
{
    public class EnrollmentService : IEnrollmentService
    {
        private readonly IEnrollmentRepository _enrollmentRepository;
        private readonly ICourseRepository _courseRepository;
        private readonly IUserRepository _userRepository;
        private readonly IExcelExportService _excelExportService;
        private readonly IFileStorageService _fileStorageService;
        private readonly IBatchRepository _batchRepository;
        private readonly ISyllabusWiseRepository _syllabusWiseRepository;
        private readonly IPushNotifier _pushNotifier;

        private const long MaxScreenshotSizeInBytes = 5 * 1024 * 1024; // 5 MB
        private const string PaymentFolder = "coaching/payment";

        public EnrollmentService(
            IEnrollmentRepository enrollmentRepository,
            ICourseRepository courseRepository,
            IUserRepository userRepository,
            IExcelExportService excelExportService,
            IFileStorageService fileStorageService,
            IBatchRepository batchRepository,
            ISyllabusWiseRepository syllabusWiseRepository,
            IPushNotifier pushNotifier)
        {
            _pushNotifier = pushNotifier;
            _syllabusWiseRepository = syllabusWiseRepository;
            _batchRepository = batchRepository;
            _fileStorageService = fileStorageService;
            _enrollmentRepository = enrollmentRepository;
            _courseRepository = courseRepository;
            _userRepository = userRepository;
            _excelExportService = excelExportService;
        }

        public async Task<List<Enrollment>> GetAllEnrollmentsAsync()
        {
            return await _enrollmentRepository.GetAllAsync();
        }

        public async Task<List<Enrollment>> GetEnrollmentsByUserIdAsync(string userId)
        {
            return await _enrollmentRepository.GetByUserIdAsync(userId);
        }

        public async Task<Enrollment> GetEnrollmentByIdAsync(string id)
        {
            var enrollment = await _enrollmentRepository.GetByIdAsync(id);
            if (enrollment == null)
            {
                throw new KeyNotFoundException(Constants.Messages.EnrollmentNotFound);
            }
            return enrollment;
        }

        public async Task<Enrollment> UpdateRefundAsync(string id, RefundStatusRequest request, string? adminUserId)
        {
            var enrollment = await _enrollmentRepository.GetByIdAsync(id)
                ?? throw new KeyNotFoundException("Enrollment not found");

            var completed = RefundHelper.Apply(enrollment, request, adminUserId);
            enrollment.UpdatedAt = DateTime.UtcNow;
            await _enrollmentRepository.UpdateAsync(id, enrollment);

            enrollment.SendPush = completed && request?.SendPush != false;
            enrollment.PushStatus = Constants.PushStatuses.None;
            if (enrollment.SendPush == true)
            {
                (enrollment.PushStatus, enrollment.PushMessage) = await _pushNotifier.SendAsync(new[] { enrollment.UserId }, "Refund completed",
                    $"Your excess payment of {RefundHelper.Rupees(enrollment.RefundedAmount ?? 0)} for this course has been successfully refunded.",
                    new Dictionary<string, string>
                    {
                        ["type"] = "refundCompleted",
                        ["enrollmentId"] = enrollment.Id,
                        ["courseId"] = enrollment.CourseId,
                        ["batchId"] = enrollment.BatchId ?? "",
                        ["refundedAmount"] = (enrollment.RefundedAmount ?? 0).ToString("0.##")
                    });
            }
            return enrollment;
        }

        public async Task<Enrollment> UpdateStatusAsync(string id, string status, string? paymentMethod, string? transactionReference, string adminUserId, string? paymentId = null, bool? sendPush = null)
        {
            if (!Constants.EnrollmentStatuses.All.Contains(status))
            {
                throw new InvalidOperationException(Constants.Messages.InvalidEnrollmentStatus);
            }

            if (!string.IsNullOrWhiteSpace(paymentMethod) && !Constants.PaymentMethods.All.Contains(paymentMethod))
            {
                throw new InvalidOperationException(Constants.Messages.InvalidPaymentMethod);
            }

            var enrollment = await _enrollmentRepository.GetByIdAsync(id);
            if (enrollment == null)
            {
                throw new KeyNotFoundException(Constants.Messages.EnrollmentNotFound);
            }

            // A student who paid in parts can only be verified once what they uploaded adds up to the course fee
            if (status == Constants.EnrollmentStatuses.Verified && enrollment.Payments.Count > 0 && enrollment.CourseAmount - enrollment.PaidAmount > 0)
            {
                throw new InvalidOperationException(
                    $"Only {enrollment.PaidAmount:0.##} of {enrollment.CourseAmount:0.##} has been paid - {enrollment.CourseAmount - enrollment.PaidAmount:0.##} is still pending, so this can't be verified yet");
            }

            // Rejecting normally means the course isn't fully paid yet: every payment keeps counting, so the student sees what is left
            // and pays only that. Status and amounts are independent: a fully paid enrollment that is rejected (even by mistake) keeps
            // its payments and the admin can still Verify it. A payment is dropped only when named (paymentId - e.g. a wrong screenshot). Undoing a rejection (Rejected -> Pending) brings back the payment dropped last.
            if (status == Constants.EnrollmentStatuses.Rejected)
            {
                var target = !string.IsNullOrWhiteSpace(paymentId)
                    ? enrollment.Payments.FirstOrDefault(p => p.PaymentId == paymentId.Trim())
                        ?? throw new InvalidOperationException("Payment not found on this enrollment")
                    : null;
                if (target is { Counted: true })
                {
                    target.Counted = false;
                    target.RejectedAt = DateTime.UtcNow;
                }
            }
            else if (status == Constants.EnrollmentStatuses.Pending && enrollment.Status == Constants.EnrollmentStatuses.Rejected)
            {
                var last = enrollment.Payments.Where(p => p.RejectedAt.HasValue).OrderByDescending(p => p.RejectedAt).FirstOrDefault();
                if (last != null)
                {
                    last.Counted = true;
                    last.RejectedAt = null;
                }
            }

            var previousStatus = enrollment.Status;
            enrollment.Status = status;

            if (!string.IsNullOrWhiteSpace(paymentMethod))
            {
                enrollment.PaymentMethod = paymentMethod;
            }

            if (!string.IsNullOrWhiteSpace(transactionReference))
            {
                transactionReference = transactionReference.Trim().ToUpperInvariant();
                await EnsureReferenceNotUsedAsync(transactionReference, enrollment.Id);
                enrollment.TransactionReference = transactionReference;
            }

            if (status == Constants.EnrollmentStatuses.Verified)
            {
                enrollment.VerifiedAt = DateTime.UtcNow;
                enrollment.VerifiedByAdminId = adminUserId;
            }
            else if (status == Constants.EnrollmentStatuses.Pending || status == Constants.EnrollmentStatuses.Rejected)
            {
                // Reverting to Pending means undoing a verification mistake - clear the record of it.
                // Dropping a previously-verified enrollment is not a mistake, so its verification
                // history (proof the course was paid for) is preserved rather than wiped here.
                enrollment.VerifiedAt = null;
                enrollment.VerifiedByAdminId = null;
            }

            await _enrollmentRepository.UpdateAsync(id, enrollment);

            // Tell the student now, so they don't have to keep opening the app to check. A Rejected one is sent every time (another
            // payment can be rejected while the status stays Rejected); Verified / Dropped only when the status actually changed.
            var hasPush = status == Constants.EnrollmentStatuses.Rejected || (status != previousStatus &&
                (status == Constants.EnrollmentStatuses.Verified || status == Constants.EnrollmentStatuses.Dropped));
            // Left out means send; the admin can turn it off with sendPush = false
            enrollment.SendPush = sendPush != false;
            enrollment.PushStatus = Constants.PushStatuses.None;
            if (hasPush && sendPush != false)
            {
                (enrollment.PushStatus, enrollment.PushMessage) = await NotifyStatusAsync(enrollment, status);
            }
            else if (sendPush == false)
            {
                enrollment.PushMessage = "Skipped: sendPush was false";
            }
            else
            {
                enrollment.PushMessage = "No push for this status change";
            }
            return enrollment;
        }

        private Task<(string Status, string? Message)> NotifyStatusAsync(Enrollment enrollment, string status)
        {
            var (title, body) = status switch
            {
                Constants.EnrollmentStatuses.Verified => ("Payment verified", $"You have successfully purchased this {enrollment.CourseName}."),
                Constants.EnrollmentStatuses.Rejected => ("Payment rejected",
                    enrollment.PendingAmount > 0
                        ? $"Your payment has been rejected. The amount paid so far is ₹{enrollment.PaidAmount:0.##}. Please complete the remaining balance payment to access the course materials."
                        : $"Your payment of ₹{enrollment.PaidAmount:0.##} is marked as rejected. No additional payment is needed - the Admin will review it again and get back to you."),
                _ => ("Dropped from course", $"You have been dropped from this {enrollment.CourseName}. If you are interested, you can enroll in another course at a later time.")
            };
            return _pushNotifier.SendAsync(new[] { enrollment.UserId }, title, body, new Dictionary<string, string>
            {
                ["type"] = "enrollmentStatus",
                ["enrollmentId"] = enrollment.Id,
                ["courseId"] = enrollment.CourseId,
                ["batchId"] = enrollment.BatchId ?? "",
                ["status"] = status
            });
        }

        public async Task<Enrollment> EnrollAsync(string userId, string? courseId, string? batchId)
        {
            if (string.IsNullOrWhiteSpace(courseId))
            {
                throw new InvalidOperationException("Course is required");
            }

            if (string.IsNullOrWhiteSpace(batchId))
            {
                throw new InvalidOperationException("Batch is required");
            }

            var course = await _courseRepository.GetByIdAsync(courseId);
            if (course == null)
            {
                throw new InvalidOperationException(Constants.Messages.CourseNotFound);
            }

            var batch = await _batchRepository.GetByIdAsync(batchId);
            if (batch == null)
            {
                throw new InvalidOperationException(Constants.Messages.BatchNotFound);
            }

            if (batch.CourseId != course.Id)
            {
                throw new InvalidOperationException(Constants.Messages.BatchCourseMismatch);
            }

            if (batch.IsExpired)
            {
                throw new InvalidOperationException(Constants.Messages.BatchExpired);
            }

            // Every batch is its own enrollment, so a student may join several batches of a course. Only the same batch is refused,
            // and a batch the student was dropped from can only be rejoined through the admin.
            var existing = (await _enrollmentRepository.GetByUserIdAsync(userId))
                .Where(e => e.CourseId == course.Id && e.BatchId == batch.Id)
                .ToList();
            if (existing.Any(e => e.Status != Constants.EnrollmentStatuses.Dropped))
            {
                throw new InvalidOperationException(Constants.Messages.BatchAlreadyEnrolled);
            }
            if (existing.Count > 0)
            {
                throw new InvalidOperationException(Constants.Messages.EnrollmentDropped);
            }

            var enrollment = new Enrollment
            {
                UserId = userId,
                CourseId = course.Id,
                CourseName = course.CourseName,
                BatchId = batch.Id,
                BatchTitle = batch.Title,
                CourseAmount = course.CourseAmount,
                TotalAmount = course.CourseAmount,
                // A free course (amount 0) has nothing to pay or verify
                Status = course.IsFree ? Constants.EnrollmentStatuses.Verified : Constants.EnrollmentStatuses.Pending,
                VerifiedAt = course.IsFree ? DateTime.UtcNow : null
            };

            return await _enrollmentRepository.CreateAsync(enrollment);
        }

        public async Task<Enrollment> UploadPaymentAttachmentAsync(string id, string userId, IFormFile file, string? transactionId, decimal? amount, DateTime? transactionDate)
        {
            var enrollment = await _enrollmentRepository.GetByIdAsync(id);
            // Same message for "missing" and "not yours" so enrollment IDs can't be probed
            if (enrollment == null || enrollment.UserId != userId)
            {
                throw new KeyNotFoundException(Constants.Messages.EnrollmentNotFound);
            }

            if (file == null || file.Length == 0)
            {
                throw new InvalidOperationException(Constants.Messages.PaymentScreenshotRequired);
            }

            var extension = Path.GetExtension(file.FileName).ToLowerInvariant();
            if (!new[] { ".jpg", ".jpeg", ".png", ".webp" }.Contains(extension))
            {
                throw new InvalidOperationException(Constants.Messages.PaymentScreenshotInvalidType);
            }

            if (file.Length > MaxScreenshotSizeInBytes)
            {
                throw new InvalidOperationException(Constants.Messages.PaymentScreenshotTooLarge);
            }

            if (enrollment.Status == Constants.EnrollmentStatuses.Verified)
            {
                throw new InvalidOperationException(Constants.Messages.PaymentAlreadyVerified);
            }

            // The full amount is already in: nothing more to pay while the admin reviews it
            if (enrollment.Payments.Count > 0 && enrollment.CourseAmount > 0 && enrollment.CourseAmount - enrollment.PaidAmount <= 0)
            {
                throw new InvalidOperationException("Your full payment has already been submitted. No further payment is needed - the Admin will review it.");
            }

            var user = await _userRepository.GetByIdAsync(userId);
            if (user == null)
            {
                throw new KeyNotFoundException(Constants.Messages.UserNotFound);
            }

            // The student sends the transaction ID (UPI reference / UTR) together with the screenshot. It is checked before anything
            // is stored, so an ID that was already used leaves no file behind.
            var reference = NormalizeReference(transactionId);
            await EnsureReferenceNotUsedAsync(reference, enrollment.Id);
            // The same payment can't be added twice to one enrollment (it would be counted twice); a rejected one can be sent again
            if (enrollment.Payments.Any(p => p.Counted && p.TransactionReference == reference))
            {
                throw new InvalidOperationException(Constants.Messages.TransactionReferenceInUse);
            }

            if (amount == null || amount <= 0)
            {
                throw new InvalidOperationException("Enter the amount paid, as shown in the screenshot");
            }
            var paidAmount = Math.Round(amount.Value, 2, MidpointRounding.AwayFromZero);

            DateTime? paidOn = null;
            if (transactionDate.HasValue)
            {
                var value = transactionDate.Value;
                paidOn = value.Kind == DateTimeKind.Unspecified ? DateTime.SpecifyKind(value, DateTimeKind.Utc) : value.ToUniversalTime();
                if (paidOn > DateTime.UtcNow.AddDays(1))
                {
                    throw new InvalidOperationException("The transaction date can't be in the future");
                }
            }

            // File is named after the student (plus application no. so two students with the same
            // name don't overwrite each other), e.g. Ajith_kumar_RSK-1004.png
            var rawName = $"{user.FirstName}_{user.LastName}_{user.ApplicationNo}".Trim('_');
            var safeName = new string(rawName.Select(c => char.IsLetterOrDigit(c) || c == '-' || c == '_' ? c : '_').ToArray());
            // One file per payment (kept for the admin), so a later upload never overwrites an earlier one
            var fileName = $"{safeName}_{enrollment.Id[^Math.Min(4, enrollment.Id.Length)..]}_{enrollment.Payments.Count + 1}{extension}";

            // An enrollment from before payments were listed has one screenshot that this upload replaces
            var oldKey = enrollment.Payments.Count == 0 ? enrollment.PaymentScreenshotKey : null;
            var (url, key) = await _fileStorageService.UploadImageAsync(file, PaymentFolder, fileName);

            enrollment.Payments.Add(new EnrollmentPayment
            {
                Amount = paidAmount,
                TransactionReference = reference,
                TransactionDate = paidOn,
                Screenshot = url,
                ScreenshotKey = key,
                UploadedAt = DateTime.UtcNow
            });
            enrollment.PaymentScreenshot = url;
            enrollment.PaymentScreenshotKey = key;
            enrollment.TransactionReference = reference;
            enrollment.PaymentMethod ??= Constants.PaymentMethods.Upi;
            if (enrollment.Status == Constants.EnrollmentStatuses.Rejected)
            {
                // Re-submitted after rejection - send it back to the admin's review queue
                enrollment.Status = Constants.EnrollmentStatuses.Pending;
            }
            var uploadedAt = DateTime.UtcNow;
            enrollment.PaymentUploadedAt = uploadedAt;
            enrollment.UpdatedAt = uploadedAt;
            await _enrollmentRepository.UpdateAsync(id, enrollment);
            await _userRepository.SetPaymentUploadedAtAsync(userId, uploadedAt);

            // Same name means the upload already overwrote the old file - deleting it would remove the new one
            if (!string.IsNullOrWhiteSpace(oldKey) && oldKey != key)
            {
                await _fileStorageService.DeleteAsync(oldKey);
            }

            return enrollment;
        }

        // Every payment's reference (the latest one for an enrollment from before payments were listed)
        public static string? AllReferences(Enrollment enrollment)
            => enrollment.Payments.Count > 0
                ? string.Join(", ", enrollment.Payments.Where(p => p.Counted).Select(p => p.TransactionReference))
                : enrollment.TransactionReference;

        // 6-35 letters or digits (UPI reference / UTR), stored in upper case
        private static string NormalizeReference(string? transactionId)
        {
            var reference = (transactionId ?? "").Trim().ToUpperInvariant();
            if (reference.Length < 6 || reference.Length > 35 || !reference.All(char.IsLetterOrDigit))
            {
                throw new InvalidOperationException(Constants.Messages.TransactionReferenceInvalid);
            }
            return reference;
        }

        // One real payment must not unlock several enrollments (or a syllabus wise payment): an ID that belongs to any other payment is refused
        private async Task EnsureReferenceNotUsedAsync(string reference, string? enrollmentId)
        {
            var owner = await _enrollmentRepository.GetByTransactionReferenceAsync(reference);
            if (owner != null && owner.Id != enrollmentId)
            {
                throw new InvalidOperationException(Constants.Messages.TransactionReferenceInUse);
            }
            if (await _syllabusWiseRepository.GetPaymentByTransactionReferenceAsync(reference) != null)
            {
                throw new InvalidOperationException(Constants.Messages.TransactionReferenceInUse);
            }
        }

        public async Task<(byte[] Content, string FileName)> ExportCourseEnrollmentsAsync(string courseId)
        {
            var course = await _courseRepository.GetByIdAsync(courseId);
            if (course == null)
            {
                throw new InvalidOperationException(Constants.Messages.CourseNotFound);
            }

            var enrollments = await _enrollmentRepository.GetByCourseIdAsync(courseId);
            var ordered = enrollments.OrderByDescending(e => e.CreatedAt).ToList();

            var rows = new List<CourseEnrollmentReportRow>();
            foreach (var enrollment in ordered)
            {
                var user = await _userRepository.GetByIdAsync(enrollment.UserId);

                rows.Add(new CourseEnrollmentReportRow
                {
                    FirstName = user?.FirstName ?? "Unknown",
                    LastName = user?.LastName ?? "",
                    ApplicationNo = user?.ApplicationNo,
                    Email = user?.Email ?? "",
                    PhoneNumber = user?.PhoneNumber ?? "",
                    District = user?.District,
                    BatchTitle = enrollment.BatchTitle,
                    Status = enrollment.Status,
                    Amount = enrollment.CourseAmount,
                    PaidAmount = enrollment.PaidAmount,
                    TransactionReference = AllReferences(enrollment)
                });
            }

            var content = _excelExportService.GenerateCourseEnrollmentExcel(course.CourseName, rows);

            var invalidChars = Path.GetInvalidFileNameChars();
            var safeCourseName = new string(course.CourseName.Select(c => invalidChars.Contains(c) || c == ' ' ? '_' : c).ToArray());
            var fileName = $"Course-{safeCourseName}.xlsx";

            return (content, fileName);
        }
    }
}
