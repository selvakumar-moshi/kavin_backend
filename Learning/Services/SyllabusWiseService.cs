using System.Globalization;
using LearningBackendAPI.DTOs;
using LearningBackendAPI.Models;
using LearningBackendAPI.Repositories;
using LearningBackendAPI.Utils;

namespace LearningBackendAPI.Services
{
    public class SyllabusWiseService : ISyllabusWiseService
    {
        private readonly ISyllabusWiseRepository _repository;
        private readonly IFolderService _folderService;
        private readonly IUserRepository _userRepository;
        private readonly IFileStorageService _fileStorageService;
        private readonly IEnrollmentRepository _enrollmentRepository;
        private readonly IExcelExportService _excelExportService;
        private readonly IPushNotifier _pushNotifier;
        private readonly TimeZoneInfo _timeZone;

        private const int MaxAccessMonths = 120;
        private const long MaxScreenshotSizeInBytes = 5 * 1024 * 1024; // 5 MB
        // Kept apart from the course payment screenshots (coaching/payment) so the two never overwrite each other
        private const string PaymentFolder = "coaching/payment/syllabus";

        public SyllabusWiseService(
            ISyllabusWiseRepository repository,
            IFolderService folderService,
            IUserRepository userRepository,
            IFileStorageService fileStorageService,
            IEnrollmentRepository enrollmentRepository,
            IExcelExportService excelExportService,
            IPushNotifier pushNotifier,
            IConfiguration configuration)
        {
            _timeZone = ScheduleHelper.ResolveTimeZone(configuration["LiveClass:TimeZone"]);
            _pushNotifier = pushNotifier;
            _excelExportService = excelExportService;
            _enrollmentRepository = enrollmentRepository;
            _repository = repository;
            _folderService = folderService;
            _userRepository = userRepository;
            _fileStorageService = fileStorageService;
        }

        // ---------- Plans (admin) ----------

        public async Task<List<SyllabusWisePlan>> GetPlansAsync(string? studentId = null)
        {
            var plans = await _repository.GetPlansAsync();
            if (studentId != null)
            {
                var payments = (await _repository.GetPaymentsAsync(studentId)).ToLookup(p => p.PlanId);
                plans = plans.Where(p => IsOpenFor(p, payments[p.Id].FirstOrDefault())).ToList();
            }
            var names = await _folderService.GetNodeNamesAsync(plans.Select(p => p.FolderId));
            foreach (var plan in plans)
            {
                plan.FolderName = plan.FolderId != null && names.TryGetValue(plan.FolderId, out var name) ? name : null;
                plan.IsClosed = IsClosed(plan);
            }
            return plans;
        }

        // validTo itself is still open, on the institute's calendar
        private bool IsClosed(SyllabusWisePlan plan) => plan.ValidTo != null && string.CompareOrdinal(
            TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, _timeZone).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), plan.ValidTo) > 0;

        // Whether the student may still see the plan. One they joined shows their own joining date and the end of their access.
        // After validTo only students who already have a payment for it (also one the admin hasn't verified yet) keep it.
        private bool IsOpenFor(SyllabusWisePlan plan, SyllabusWisePayment? payment)
        {
            if (payment == null && IsClosed(plan))
            {
                return false;
            }
            plan.JoinedAt = payment?.JoinedAt;
            if (payment?.ExpireAt != null)
            {
                plan.ExpireAt = payment.ExpireAt;
            }
            return !plan.IsExpired;
        }

        public async Task<SyllabusWisePlan> GetPlanAsync(string id, string? studentId = null)
        {
            var plan = await _repository.GetPlanByIdAsync(id);
            if (plan == null || (studentId != null && !IsOpenFor(plan, await _repository.GetPaymentAsync(studentId, id))))
            {
                throw new KeyNotFoundException("Syllabus wise plan not found");
            }
            await FillDetailsAsync(plan);
            return plan;
        }

        private static void EnsureValidAccessMonths(int? months)
        {
            if (months is null or < 1 or > MaxAccessMonths)
            {
                throw new InvalidOperationException($"Access duration is required and must be from 1 to {MaxAccessMonths} months");
            }
        }

        private static string? ParseDay(string? value) => string.IsNullOrWhiteSpace(value)
            ? null
            : ScheduleHelper.ParseDate(value).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

        private static void EnsureValidDates(string? from, string? to)
        {
            if (from != null && to != null && string.CompareOrdinal(to, from) < 0)
            {
                throw new InvalidOperationException("To date can't be earlier than the from date");
            }
        }

        private async Task FillDetailsAsync(SyllabusWisePlan plan)
        {
            plan.IsClosed = IsClosed(plan);
            var names = await _folderService.GetNodeNamesAsync(new[] { plan.FolderId });
            plan.FolderName = plan.FolderId != null && names.TryGetValue(plan.FolderId, out var name) ? name : null;
        }

        // Blank = no folder (covers every syllabusWise quiz); otherwise it must be a folder or sub folder that exists
        private async Task<string?> ResolveFolderIdAsync(string? folderId)
        {
            if (string.IsNullOrWhiteSpace(folderId))
            {
                return null;
            }
            var id = folderId.Trim();
            if (!(await _folderService.GetNodeNamesAsync(new[] { id })).ContainsKey(id))
            {
                throw new InvalidOperationException("Folder not found");
            }
            return id;
        }

        public async Task<SyllabusWisePlan> CreatePlanAsync(SyllabusWisePlanRequest request)
        {
            if (string.IsNullOrWhiteSpace(request.Title))
            {
                throw new InvalidOperationException("Title is required");
            }
            if (request.Amount == null || request.Amount < 0)
            {
                throw new InvalidOperationException("Amount is required and can't be negative");
            }
            EnsureValidAccessMonths(request.AccessMonths);
            var (validFrom, validTo) = (ParseDay(request.ValidFrom), ParseDay(request.ValidTo));
            EnsureValidDates(validFrom, validTo);

            var folderId = await ResolveFolderIdAsync(request.FolderId);
            ValidatePlanImage(request.Image);
            ValidatePlanFile(request.File);
            var newPlan = new SyllabusWisePlan
            {
                Title = request.Title.Trim(),
                Description = string.IsNullOrWhiteSpace(request.Description) ? null : request.Description.Trim(),
                Amount = request.Amount.Value,
                FolderId = folderId,
                AccessMonths = request.AccessMonths,
                ValidFrom = validFrom,
                ValidTo = validTo
            };
            if (request.Image != null)
            {
                (newPlan.ImageUrl, newPlan.ImageKey) = await UploadPlanImageAsync(request.Image);
            }
            if (request.File is { Length: > 0 })
            {
                try
                {
                    (newPlan.FileUrl, newPlan.FileKey, newPlan.FileName) = await UploadPlanFileAsync(request.File);
                }
                catch
                {
                    await DeleteFileQuietlyAsync(newPlan.ImageKey);
                    throw;
                }
            }

            SyllabusWisePlan plan;
            try
            {
                plan = await _repository.CreatePlanAsync(newPlan);
            }
            catch
            {
                await DeleteFileQuietlyAsync(newPlan.ImageKey);
                await DeleteFileQuietlyAsync(newPlan.FileKey);
                throw;
            }
            await FillDetailsAsync(plan);

            plan.SendPush = request.SendPush == true;
            plan.PushStatus = Constants.PushStatuses.None;
            if (request.SendPush == true && plan.IsClosed)
            {
                plan.PushMessage = "Not sent - the To Date has already passed, so new students can't see this plan";
            }
            else if (request.SendPush == true)
            {
                // No planId in the data: the app opens My Courses for it, and a new plan is not bought yet
                (plan.PushStatus, plan.PushMessage) = await _pushNotifier.SendAsync(null, "New syllabus wise plan available",
                    $"{plan.Title} is now available. Open the app to see the details.",
                    new Dictionary<string, string>
                    {
                        ["type"] = "newSyllabusPlan",
                        ["contentType"] = Constants.ContentTypes.SyllabusPlan,
                        ["contentId"] = plan.Id,
                        ["moduleName"] = Constants.AppModules.SyllabusWise
                    });
            }
            return plan;
        }

        public async Task<SyllabusWisePlan> UpdatePlanAsync(string id, SyllabusWisePlanRequest request)
        {
            var plan = await GetPlanAsync(id);

            if (request.Title != null)
            {
                if (string.IsNullOrWhiteSpace(request.Title))
                {
                    throw new InvalidOperationException("Title can't be empty");
                }
                plan.Title = request.Title.Trim();
            }
            if (request.Description != null)
            {
                plan.Description = string.IsNullOrWhiteSpace(request.Description) ? null : request.Description.Trim();
            }
            if (request.Amount != null)
            {
                if (request.Amount < 0)
                {
                    throw new InvalidOperationException("Amount can't be negative");
                }
                plan.Amount = request.Amount.Value;
            }
            // Only changes what students pay for from now on; payments already made keep the folder they covered
            if (request.FolderId != null)
            {
                plan.FolderId = await ResolveFolderIdAsync(request.FolderId);
            }
            // Months from joining take the place of the fixed end date an older plan may have
            if (request.AccessMonths.HasValue)
            {
                EnsureValidAccessMonths(request.AccessMonths);
                plan.AccessMonths = request.AccessMonths;
                plan.ExpireAt = null;
            }
            if (request.ValidFrom != null) plan.ValidFrom = ParseDay(request.ValidFrom);
            if (request.ValidTo != null) plan.ValidTo = ParseDay(request.ValidTo);
            EnsureValidDates(plan.ValidFrom, plan.ValidTo);

            ValidatePlanImage(request.Image);
            ValidatePlanFile(request.File);
            var oldImageKey = plan.ImageKey;
            var imageChanged = false;
            if (request.Image != null)
            {
                (plan.ImageUrl, plan.ImageKey) = await UploadPlanImageAsync(request.Image);
                imageChanged = true;
            }
            else if (request.RemoveImage == true && plan.ImageKey != null)
            {
                plan.ImageUrl = null;
                plan.ImageKey = null;
                imageChanged = true;
            }

            // The PDF: a new one replaces the saved one; removeFile takes it away
            var oldFileKey = plan.FileKey;
            var fileChanged = false;
            var fileUploaded = false;
            if (request.File is { Length: > 0 })
            {
                try
                {
                    (plan.FileUrl, plan.FileKey, plan.FileName) = await UploadPlanFileAsync(request.File);
                }
                catch
                {
                    if (request.Image != null) await DeleteFileQuietlyAsync(plan.ImageKey);
                    throw;
                }
                fileChanged = fileUploaded = true;
            }
            else if (request.RemoveFile == true && plan.FileKey != null)
            {
                (plan.FileUrl, plan.FileKey, plan.FileName) = (null, null, null);
                fileChanged = true;
            }

            try
            {
                await _repository.UpdatePlanAsync(plan);
            }
            catch
            {
                // Keep the old files; drop the ones just uploaded
                if (request.Image != null) await DeleteFileQuietlyAsync(plan.ImageKey);
                if (fileUploaded) await DeleteFileQuietlyAsync(plan.FileKey);
                throw;
            }
            // The old files go only once the plan no longer points at them
            if (imageChanged) await DeleteFileQuietlyAsync(oldImageKey);
            if (fileChanged) await DeleteFileQuietlyAsync(oldFileKey);
            await FillDetailsAsync(plan);
            return plan;
        }

        private const string PlanImageFolder = "coaching/SyllabusWise";
        private static readonly string[] PlanImageExtensions = { ".jpg", ".jpeg", ".png", ".webp" };

        // Checked before anything is saved or uploaded
        private static void ValidatePlanImage(IFormFile? file)
        {
            if (file == null) return;
            if (file.Length == 0)
                throw new InvalidOperationException("Image is empty");
            if (!PlanImageExtensions.Contains(Path.GetExtension(file.FileName).ToLowerInvariant()))
                throw new InvalidOperationException("Only JPG, PNG, or WEBP images are allowed");
            if (file.Length > MaxScreenshotSizeInBytes)
                throw new InvalidOperationException("Image size must not exceed 5 MB");
        }

        // Straight under coaching/SyllabusWise (the storage service adds the one "/"), with a short unique suffix so two plans
        // uploading the same file name never overwrite or delete each other's file
        private static string UniqueName(string fileName)
        {
            var name = Path.GetFileName(fileName);
            return $"{Path.GetFileNameWithoutExtension(name)}_{Guid.NewGuid().ToString("N")[..8]}{Path.GetExtension(name)}";
        }

        private Task<(string Url, string Key)> UploadPlanImageAsync(IFormFile file) =>
            _fileStorageService.UploadImageAsync(file, PlanImageFolder, UniqueName(file.FileName));

        private const long MaxPlanFileSizeInBytes = 20 * 1024 * 1024; // 20 MB

        // The plan's PDF: checked before anything is saved or uploaded
        private static void ValidatePlanFile(IFormFile? file)
        {
            if (file == null) return;
            if (file.Length == 0)
                throw new InvalidOperationException("File is empty");
            if (!string.Equals(Path.GetExtension(file.FileName), ".pdf", StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Only PDF files are allowed");
            if (file.Length > MaxPlanFileSizeInBytes)
                throw new InvalidOperationException("File size must not exceed 20 MB");
        }

        // Same folder and naming as the image; fileName keeps the name the admin uploaded, for display
        private async Task<(string Url, string Key, string Name)> UploadPlanFileAsync(IFormFile file)
        {
            var name = Path.GetFileName(file.FileName);
            var (url, key) = await _fileStorageService.UploadPdfAsync(file, PlanImageFolder, UniqueName(name));
            return (url, key, name);
        }

        // A file that can't be deleted from S3 must not fail the change - it is only an orphan
        private async Task DeleteFileQuietlyAsync(string? key)
        {
            if (string.IsNullOrWhiteSpace(key)) return;
            try { await _fileStorageService.DeleteAsync(key); } catch { }
        }

        public async Task DeletePlanAsync(string id)
        {
            var plan = await GetPlanAsync(id);
            if (await _repository.DeletePlanAsync(id))
            {
                await DeleteFileQuietlyAsync(plan.ImageKey);
                await DeleteFileQuietlyAsync(plan.FileKey);
            }
        }

        // ---------- Payments ----------

        // Same manual flow as a course payment: the student uploads a screenshot, the payment is Pending, and only the
        // admin can set it to Verified or Rejected. A Rejected payment can be resubmitted with a new screenshot (back to Pending).
        public async Task<SyllabusWisePaymentDto> SubmitPaymentAsync(string userId, SyllabusWisePaymentRequest request)
        {
            var file = request.File;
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

            var plan = await ResolvePlanAsync(request.PlanId);

            var payment = await _repository.GetPaymentAsync(userId, plan.Id);
            if (payment?.PaymentStatus == Constants.PaymentStatuses.Verified)
            {
                // Already verified: nothing to pay again, and a late upload never takes access away
                throw new InvalidOperationException(payment.IsExpired ? Constants.Messages.SyllabusAccessEnded : "Payment is already verified for this plan");
            }
            if (plan.IsExpired)
            {
                throw new InvalidOperationException(Constants.Messages.SyllabusPlanExpired);
            }
            if (payment == null && IsClosed(plan))
            {
                throw new InvalidOperationException(Constants.Messages.SyllabusPlanClosed);
            }
            // The fee is fixed once the first payment is in (a later plan price change doesn't move the goalposts)
            if (payment != null && payment.Payments.Count > 0 && payment.Amount > 0 && payment.Amount - payment.PaidAmount <= 0)
            {
                throw new InvalidOperationException("Your full payment has already been submitted. No further payment is needed - the Admin will review it.");
            }

            var user = await _userRepository.GetByIdAsync(userId)
                ?? throw new KeyNotFoundException(Constants.Messages.UserNotFound);

            // A transaction ID that is sent must not belong to any other payment (course or syllabus wise)
            // Required, 6-35 letters or digits (UPI reference / UTR), stored in upper case - same as a course payment
            var reference = (request.TransactionReference ?? "").Trim().ToUpperInvariant();
            if (reference.Length < 6 || reference.Length > 35 || !reference.All(char.IsLetterOrDigit))
            {
                throw new InvalidOperationException(Constants.Messages.TransactionReferenceInvalid);
            }
            {
                var courseOwner = await _enrollmentRepository.GetByTransactionReferenceAsync(reference);
                var syllabusOwner = await _repository.GetPaymentByTransactionReferenceAsync(reference);
                if (courseOwner != null || (syllabusOwner != null && syllabusOwner.Id != payment?.Id))
                {
                    throw new InvalidOperationException(Constants.Messages.TransactionReferenceInUse);
                }
                // The same payment can't be added twice (it would be counted twice); a rejected one can be sent again
                if (payment != null && payment.Payments.Any(p => p.Counted && p.TransactionReference == reference))
                {
                    throw new InvalidOperationException(Constants.Messages.TransactionReferenceInUse);
                }
            }

            if (request.Amount == null || request.Amount <= 0)
            {
                throw new InvalidOperationException("Enter the amount paid, as shown in the screenshot");
            }
            var paidAmount = Math.Round(request.Amount.Value, 2, MidpointRounding.AwayFromZero);

            DateTime? paidOn = null;
            if (request.TransactionDate.HasValue)
            {
                var value = request.TransactionDate.Value;
                paidOn = value.Kind == DateTimeKind.Unspecified ? DateTime.SpecifyKind(value, DateTimeKind.Utc) : value.ToUniversalTime();
                if (paidOn > DateTime.UtcNow.AddDays(1))
                {
                    throw new InvalidOperationException("The transaction date can't be in the future");
                }
            }

            // Named after the student (plus application no.), one file per payment so a later upload never overwrites an earlier one,
            // e.g. Ajith_kumar_RSK-1004_<planId>_1.png
            var count = payment?.Payments.Count ?? 0;
            var rawName = $"{user.FirstName}_{user.LastName}_{user.ApplicationNo}_{plan.Id}".Trim('_');
            var safeName = new string(rawName.Select(c => char.IsLetterOrDigit(c) || c == '-' || c == '_' ? c : '_').ToArray());
            // A payment from before payments were listed has one screenshot that this upload replaces
            var oldKey = count == 0 ? payment?.PaymentScreenshotKey : null;
            var (url, key) = await _fileStorageService.UploadImageAsync(file, PaymentFolder, $"{safeName}_{count + 1}{extension}");

            var isNew = payment == null;
            payment ??= new SyllabusWisePayment { UserId = userId, PlanId = plan.Id };
            if (payment.Payments.Count == 0)
            {
                // The plan's current title, amount, folder and access months are copied now, so later plan edits don't rewrite what was paid
                payment.PlanTitle = plan.Title;
                payment.Amount = plan.Amount;
                payment.FolderId = plan.FolderId;
                payment.AccessMonths = plan.AccessMonths;
            }
            var uploadedAt = DateTime.UtcNow;
            payment.Payments.Add(new EnrollmentPayment
            {
                Amount = paidAmount,
                TransactionReference = reference,
                TransactionDate = paidOn,
                Screenshot = url,
                ScreenshotKey = key,
                UploadedAt = uploadedAt
            });
            payment.PaymentMethod = string.IsNullOrWhiteSpace(request.PaymentMethod) ? payment.PaymentMethod : request.PaymentMethod.Trim();
            payment.TransactionReference = reference;
            payment.PaymentScreenshot = url;
            payment.PaymentScreenshotKey = key;
            payment.PaymentUploadedAt = uploadedAt;
            // New, or sent again after a rejection: goes to the admin's review queue
            payment.PaymentStatus = Constants.PaymentStatuses.Pending;
            payment.VerifiedAt = null;
            payment.VerifiedByAdminId = null;

            if (isNew)
            {
                await _repository.CreatePaymentAsync(payment);
            }
            else
            {
                await _repository.UpdatePaymentAsync(payment);
            }
            await _userRepository.SetPaymentUploadedAtAsync(userId, uploadedAt);

            // Same name means the upload already overwrote the old file - deleting it would remove the new one
            if (!string.IsNullOrWhiteSpace(oldKey) && oldKey != key)
            {
                await _fileStorageService.DeleteAsync(oldKey);
            }
            return ToDto(payment);
        }

        public async Task<SyllabusAccess> GetAccessAsync(string userId)
        {
            var access = new SyllabusAccess();
            foreach (var payment in await _repository.GetVerifiedPaymentsAsync(userId))
            {
                if (string.IsNullOrWhiteSpace(payment.FolderId))
                {
                    access.All = true;
                    continue;
                }
                access.FolderIds.Add(payment.FolderId);
                // The id may be a top-level folder or a sub folder: this returns the sub folders below it (and itself, if it is one)
                access.SubFolderIds.UnionWith(await _folderService.GetSubtreeIdsAsync(payment.FolderId));
            }
            return access;
        }

        public async Task<List<SyllabusWisePaymentDto>> GetPaymentsAsync(string? userId)
            => (await _repository.GetPaymentsAsync(userId)).Select(ToDto).ToList();

        public async Task<List<SyllabusWisePaymentDto>> GetMyPaymentsAsync(string userId)
            => (await _repository.GetPaymentsAsync(userId)).Where(p => !p.IsExpired).Select(ToDto).ToList();

        public async Task<SyllabusWisePaymentDto> UpdateRefundAsync(string id, RefundStatusRequest request, string? adminUserId)
        {
            var payment = await _repository.GetPaymentByIdAsync(id)
                ?? throw new KeyNotFoundException("Payment not found");

            var completed = RefundHelper.Apply(payment, request, adminUserId);
            payment.UpdatedAt = DateTime.UtcNow;
            await _repository.UpdatePaymentAsync(payment);

            var dto = ToDto(payment);
            dto.SendPush = completed && request?.SendPush != false;
            dto.PushStatus = Constants.PushStatuses.None;
            if (dto.SendPush == true)
            {
                (dto.PushStatus, dto.PushMessage) = await _pushNotifier.SendAsync(new[] { payment.UserId }, "Refund completed",
                    $"Your excess payment of {RefundHelper.Rupees(payment.RefundedAmount ?? 0)} for this syllabus has been successfully refunded.",
                    new Dictionary<string, string>
                    {
                        ["type"] = "refundCompleted",
                        ["paymentId"] = payment.Id,
                        ["planId"] = payment.PlanId,
                        ["refundedAmount"] = (payment.RefundedAmount ?? 0).ToString("0.##")
                    });
            }
            return dto;
        }

        public async Task<(byte[] Content, string FileName)> ExportPaymentsAsync()
        {
            var payments = await _repository.GetPaymentsAsync();
            var users = (await _userRepository.GetAllByRoleAsync(Constants.Roles.User)).ToDictionary(u => u.Id);

            var rows = new List<SyllabusWisePaymentReportRow>();
            foreach (var payment in payments)
            {
                // A deleted student has no details to show, so the payment is left out
                if (!users.TryGetValue(payment.UserId, out var user)) continue;
                rows.Add(new SyllabusWisePaymentReportRow
                {
                    ApplicationNo = user.ApplicationNo,
                    FirstName = user.FirstName,
                    LastName = user.LastName,
                    District = user.District,
                    Email = user.Email,
                    PhoneNumber = user.PhoneNumber ?? "",
                    SyllabusName = payment.PlanTitle,
                    Status = payment.PaymentStatus,
                    Amount = payment.Amount,
                    PaidAmount = payment.PaidAmount,
                    TransactionReference = AllReferences(payment)
                });
            }

            return (_excelExportService.GenerateSyllabusWisePaymentsExcel(rows), $"SyllabusWise_{DateTime.UtcNow:yyyyMMdd_HHmm}.xlsx");
        }

        public async Task<SyllabusWisePaymentDto> UpdatePaymentStatusAsync(string id, SyllabusWisePaymentStatusRequest request, string? adminUserId = null)
        {
            var payment = await _repository.GetPaymentByIdAsync(id)
                ?? throw new KeyNotFoundException("Payment not found");

            var status = Constants.PaymentStatuses.Normalize(request.PaymentStatus);

            // A student who paid in parts can only be verified once what they uploaded adds up to the plan's fee
            if (status == Constants.PaymentStatuses.Verified && payment.Payments.Count > 0 && payment.Amount - payment.PaidAmount > 0)
            {
                throw new InvalidOperationException(
                    $"Only {payment.PaidAmount:0.##} of {payment.Amount:0.##} has been paid - {payment.Amount - payment.PaidAmount:0.##} is still pending, so this can't be verified yet");
            }

            // Status and amounts are independent: rejecting keeps every payment (a fully paid one rejected by mistake can still be
            // verified). A payment is dropped only when named (paymentId - e.g. a wrong screenshot). Undoing a rejection
            // (Rejected -> Pending) brings back the payment dropped last.
            if (status == Constants.PaymentStatuses.Rejected)
            {
                if (!string.IsNullOrWhiteSpace(request.PaymentId))
                {
                    var target = payment.Payments.FirstOrDefault(p => p.PaymentId == request.PaymentId.Trim())
                        ?? throw new InvalidOperationException("Payment not found on this plan payment");
                    if (target.Counted)
                    {
                        target.Counted = false;
                        target.RejectedAt = DateTime.UtcNow;
                    }
                }
            }
            else if (status == Constants.PaymentStatuses.Pending && payment.PaymentStatus == Constants.PaymentStatuses.Rejected)
            {
                var last = payment.Payments.Where(p => p.RejectedAt.HasValue).OrderByDescending(p => p.RejectedAt).FirstOrDefault();
                if (last != null)
                {
                    last.Counted = true;
                    last.RejectedAt = null;
                }
            }

            var previousStatus = payment.PaymentStatus;
            payment.PaymentStatus = status;
            var verified = payment.PaymentStatus == Constants.PaymentStatuses.Verified;
            // The access starts here: verifying a payment that already is must not start it again
            payment.VerifiedAt = !verified ? null : previousStatus == status ? payment.VerifiedAt ?? DateTime.UtcNow : DateTime.UtcNow;
            payment.VerifiedByAdminId = verified ? adminUserId : null;
            await _repository.UpdatePaymentAsync(payment);

            // Tell the student now, like course payments: Rejected every time (another payment can be rejected while the status stays
            // Rejected), Verified only when the status actually changed. Pending has no push. sendPush = false turns it off.
            var dto = ToDto(payment);
            var hasPush = status == Constants.PaymentStatuses.Rejected ||
                (status == Constants.PaymentStatuses.Verified && previousStatus != status);
            dto.SendPush = request.SendPush != false;
            dto.PushStatus = Constants.PushStatuses.None;
            if (hasPush && request.SendPush != false)
            {
                (dto.PushStatus, dto.PushMessage) = await NotifyStatusAsync(payment, status);
            }
            else if (request.SendPush == false)
            {
                dto.PushMessage = "Skipped: sendPush was false";
            }
            else
            {
                dto.PushMessage = "No push for this status change";
            }
            return dto;
        }

        private Task<(string Status, string? Message)> NotifyStatusAsync(SyllabusWisePayment payment, string status)
        {
            var (title, body) = status == Constants.PaymentStatuses.Verified
                ? ("Payment verified", $"Your payment for {payment.PlanTitle} is verified. You now have access to the syllabus materials.")
                : ("Payment rejected", payment.PaymentMessage);
            return _pushNotifier.SendAsync(new[] { payment.UserId }, title, body, new Dictionary<string, string>
            {
                ["type"] = "syllabusWisePaymentStatus",
                ["paymentId"] = payment.Id,
                ["planId"] = payment.PlanId,
                ["status"] = status
            });
        }

        // The plan the payment is for; planId can be left out while there is only one plan
        private async Task<SyllabusWisePlan> ResolvePlanAsync(string? planId)
        {
            if (!string.IsNullOrWhiteSpace(planId))
            {
                return await _repository.GetPlanByIdAsync(planId.Trim())
                    ?? throw new InvalidOperationException("Syllabus wise plan not found");
            }

            var plans = (await _repository.GetPlansAsync()).Where(p => !p.IsExpired).ToList();
            return plans.Count switch
            {
                0 => throw new InvalidOperationException("No syllabus wise plan exists yet"),
                1 => plans[0],
                _ => throw new InvalidOperationException("planId is required - there is more than one syllabus wise plan")
            };
        }

        // Every payment's reference (the latest one for a payment from before payments were listed)
        public static string? AllReferences(SyllabusWisePayment payment)
            => payment.Payments.Count > 0
                ? string.Join(", ", payment.Payments.Where(p => p.Counted && !string.IsNullOrEmpty(p.TransactionReference)).Select(p => p.TransactionReference))
                : payment.TransactionReference;

        public static SyllabusWisePaymentDto ToDto(SyllabusWisePayment payment) => new()
        {
            PaymentId = payment.Id,
            UserId = payment.UserId,
            PlanId = payment.PlanId,
            PlanTitle = payment.PlanTitle,
            FolderId = payment.FolderId,
            Amount = payment.Amount,
            PaidAmount = payment.PaidAmount,
            PendingAmount = payment.PendingAmount,
            ExcessAmount = payment.ExcessAmount,
            RefundStatus = payment.RefundStatus,
            RefundedAmount = payment.RefundedAmount,
            RefundReference = payment.RefundReference,
            RefundedAt = payment.RefundedAt,
            PaymentState = payment.PaymentState,
            PaymentMessage = payment.PaymentMessage,
            Payments = payment.Payments.OrderBy(p => p.UploadedAt).ToList(),
            PaymentMethod = payment.PaymentMethod,
            TransactionReference = payment.TransactionReference,
            PaymentScreenshot = payment.PaymentScreenshot,
            PaymentStatus = payment.PaymentStatus,
            VerifiedAt = payment.VerifiedAt,
            JoinedAt = payment.JoinedAt,
            ExpireAt = payment.ExpireAt,
            IsExpired = payment.IsExpired,
            CreatedAt = payment.CreatedAt
        };
    }
}
