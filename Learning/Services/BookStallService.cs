using LearningBackendAPI.DTOs;
using LearningBackendAPI.Models;
using LearningBackendAPI.Repositories;
using LearningBackendAPI.Utils;

namespace LearningBackendAPI.Services
{
    public interface IBookStallService
    {
        Task<BookStallBook> CreateBookAsync(BookStallRequest request);
        Task<BookStallBook> UpdateBookAsync(string id, BookStallRequest request);
        Task DeleteBookAsync(string id);
        /// <summary>Admin: every book with every field. Student: every book, but fileUrl only for the ones they may open.</summary>
        Task<PagedResult<BookStallBook>> SearchBooksAsync(string userId, bool isAdmin, BookStallSearchRequest? request);
        Task<BookStallBook> GetBookAsync(string id, string userId, bool isAdmin);

        /// <summary>Student: pays for a Paid / Sale book by uploading the payment screenshot (or uploads it again after a rejection).</summary>
        Task<BookStallOrder> PlaceOrderAsync(string userId, string bookId, BookStallOrderRequest request);
        Task<List<BookStallOrder>> GetMyOrdersAsync(string userId);
        /// <summary>Admin: any order. Student: only their own (anything else is "not found").</summary>
        Task<BookStallOrder> GetOrderAsync(string id, string userId, bool isAdmin);
        Task<PagedResult<BookStallOrder>> SearchOrdersAsync(BookStallOrderSearchRequest? request);
        /// <summary>Admin only: verify / reject the payment, and for a Sale book move it to Packed, then Shipped (Delivered is the student's).</summary>
        Task<BookStallOrder> UpdateOrderStatusAsync(string id, BookStallOrderStatusRequest request, string adminUserId);
        /// <summary>Admin only: records the refund of an order's excess payment (Pending / Completed), as for courses and syllabus.</summary>
        Task<BookStallOrder> UpdateOrderRefundAsync(string orderId, RefundStatusRequest request, string? adminUserId);
        /// <summary>Student only: confirms their shipped Sale order arrived (Shipped -> Delivered).</summary>
        Task<BookStallOrder> ConfirmDeliveryAsync(string orderId, string userId);
    }

    public class BookStallService : IBookStallService
    {
        private const long MaxImageSize = 5 * 1024 * 1024;     // 5 MB
        private const long MaxPdfSize = 50 * 1024 * 1024;      // 50 MB
        private const long MaxScreenshotSize = 5 * 1024 * 1024;
        // Sample (inside book) images of a Paid or Sale book
        private const int MaxInsideImages = 10;
        private static readonly string[] ImageExtensions = { ".jpg", ".jpeg", ".png", ".webp" };
        private const string BookFolder = "coaching/BookStall";
        private const string PaymentFolder = "coaching/BookStall/payment";

        private readonly IBookStallRepository _repository;
        private readonly IFolderService _folderService;
        private readonly IFileStorageService _fileStorageService;
        private readonly IUserRepository _userRepository;
        private readonly IEnrollmentRepository _enrollmentRepository;
        private readonly ISyllabusWiseRepository _syllabusWiseRepository;
        private readonly IPushNotifier _pushNotifier;

        public BookStallService(
            IBookStallRepository repository,
            IFolderService folderService,
            IFileStorageService fileStorageService,
            IUserRepository userRepository,
            IEnrollmentRepository enrollmentRepository,
            ISyllabusWiseRepository syllabusWiseRepository,
            IPushNotifier pushNotifier)
        {
            _repository = repository;
            _folderService = folderService;
            _fileStorageService = fileStorageService;
            _userRepository = userRepository;
            _enrollmentRepository = enrollmentRepository;
            _syllabusWiseRepository = syllabusWiseRepository;
            _pushNotifier = pushNotifier;
        }

        // ================================================================ Books (admin)

        public async Task<BookStallBook> CreateBookAsync(BookStallRequest request)
        {
            // Everything is optional; a type that is sent must be one of the three (none sent = Free)
            var type = string.IsNullOrWhiteSpace(request.BookStallType)
                ? Constants.BookStallTypes.Free
                : Constants.BookStallTypes.Normalize(request.BookStallType)
                    ?? throw new InvalidOperationException(Constants.BookStallTypes.InvalidMessage);

            var book = new BookStallBook
            {
                Title = request.Title?.Trim() ?? string.Empty,
                Description = Clean(request.Description),
                BookStallType = type,
                ModuleName = ContentPushService.CleanModuleName(request.ModuleName)
            };
            await ApplyCommonAsync(book, request, isCreate: true);

            var uploaded = new List<string>();
            try
            {
                await ApplyFilesAsync(book, request, uploaded, removed: new List<string>());
                await _repository.CreateBookAsync(book);
            }
            catch
            {
                // Nothing was saved: don't leave the files just uploaded behind in S3
                foreach (var key in uploaded)
                {
                    await _fileStorageService.DeleteAsync(key);
                }
                throw;
            }
            await FillFolderNamesAsync(new List<BookStallBook> { book });
            return book;
        }

        public async Task<BookStallBook> UpdateBookAsync(string id, BookStallRequest request)
        {
            var book = await _repository.GetBookByIdAsync(id) ?? throw new KeyNotFoundException("Book not found");

            if (request.Title != null)
            {
                book.Title = request.Title.Trim();
            }
            if (request.Description != null)
            {
                book.Description = Clean(request.Description);
            }
            if (request.ModuleName != null)
            {
                book.ModuleName = ContentPushService.CleanModuleName(request.ModuleName);
            }
            if (!string.IsNullOrWhiteSpace(request.BookStallType))
            {
                var type = Constants.BookStallTypes.Normalize(request.BookStallType)
                    ?? throw new InvalidOperationException(Constants.BookStallTypes.InvalidMessage);
                if (type != book.BookStallType && (await _repository.GetOrdersByBookAsync(book.Id)).Count > 0)
                {
                    throw new InvalidOperationException("Students have already ordered this book, so its type can't be changed");
                }
                book.BookStallType = type;
            }
            await ApplyCommonAsync(book, request, isCreate: false);

            var uploaded = new List<string>();
            var removed = new List<string>();
            try
            {
                await ApplyFilesAsync(book, request, uploaded, removed);
                await _repository.UpdateBookAsync(book);
            }
            catch
            {
                foreach (var key in uploaded)
                {
                    await _fileStorageService.DeleteAsync(key);
                }
                throw;
            }

            // Old files go only after the update is saved, so a failed update never loses a file the book still points to.
            // A key that another book also points to (older uploads shared one folder) is left alone
            foreach (var key in removed.Where(k => !string.IsNullOrWhiteSpace(k) && !uploaded.Contains(k)).Distinct())
            {
                if (!await _repository.IsKeyUsedAsync(key, exceptBookId: book.Id))
                {
                    await _fileStorageService.DeleteAsync(key);
                }
            }
            await FillFolderNamesAsync(new List<BookStallBook> { book });
            return book;
        }

        public async Task DeleteBookAsync(string id)
        {
            var book = await _repository.GetBookByIdAsync(id) ?? throw new KeyNotFoundException("Book not found");
            // A paid-for book must stay: students who bought it keep their access / order history
            if ((await _repository.GetOrdersByBookAsync(id)).Any(o => !Constants.BookOrderStatuses.Closed.Contains(o.Status)))
            {
                throw new InvalidOperationException("Students have ordered this book, so it can't be deleted");
            }
            if (await _repository.DeleteBookAsync(id))
            {
                foreach (var key in AllKeys(book).Distinct())
                {
                    if (!await _repository.IsKeyUsedAsync(key, exceptBookId: book.Id))
                    {
                        await _fileStorageService.DeleteAsync(key);
                    }
                }
            }
        }

        // Type-dependent fields: amount and folder
        private async Task ApplyCommonAsync(BookStallBook book, BookStallRequest request, bool isCreate)
        {
            if (book.BookStallType == Constants.BookStallTypes.Free)
            {
                book.Amount = 0;
            }
            else
            {
                // Optional (students can't order the book until it has a price); a price that is sent must be above 0
                if (request.Amount.HasValue)
                {
                    if (request.Amount.Value <= 0)
                    {
                        throw new InvalidOperationException("Amount must be greater than 0 for a Paid or Sale book");
                    }
                    book.Amount = Math.Round(request.Amount.Value, 2, MidpointRounding.AwayFromZero);
                }
            }

            // Folder: optional. Update: "" takes the book out of its folder; a sub folder alone stays inside the current folder
            if (request.FolderId != null && request.FolderId.Trim().Length == 0)
            {
                book.FolderId = null;
                book.SubFolderId = null;
            }
            else if (!string.IsNullOrWhiteSpace(request.FolderId) || !string.IsNullOrWhiteSpace(request.SubFolderId))
            {
                var folderId = string.IsNullOrWhiteSpace(request.FolderId) ? book.FolderId : request.FolderId.Trim();
                if (string.IsNullOrWhiteSpace(folderId))
                {
                    throw new InvalidOperationException("Choose a folder for the sub folder");
                }
                var folder = await _folderService.ValidateAsync(folderId, request.SubFolderId);
                book.FolderId = folder.FolderId;
                book.SubFolderId = folder.SubFolderId;
            }
        }

        // Uploads / removals. New keys go into "uploaded" (deleted again if saving fails), replaced ones into "removed" (deleted after saving)
        private async Task ApplyFilesAsync(BookStallBook book, BookStallRequest request, List<string> uploaded, List<string> removed)
        {
            // Paid and Sale books show sample pages (a front image and inside book images); a Free book has none
            var hasSamples = book.BookStallType is Constants.BookStallTypes.Paid or Constants.BookStallTypes.Sale;

            // Everything is checked before anything is uploaded
            if (request.Image is { Length: > 0 }) ValidateImage(request.Image, "Image");
            if (request.File is { Length: > 0 }) ValidatePdf(request.File);
            if (request.SampleFrontImage is { Length: > 0 }) ValidateImage(request.SampleFrontImage, "Sample front image");
            var newInside = (request.InsideBookImage ?? new List<IFormFile>()).Where(f => f is { Length: > 0 }).ToList();
            newInside.ForEach(f => ValidateImage(f, "Inside book image"));
            if (!hasSamples && (request.SampleFrontImage is { Length: > 0 } || newInside.Count > 0))
            {
                throw new InvalidOperationException("Sample front image and inside book images are only for Paid and Sale books");
            }

            // Saved images stay unless they are removed by URL (or all at once); a Free book keeps none
            var keptInside = book.InsideBookImages;
            if (request.RemoveAllInsideBookImages == true || !hasSamples)
            {
                keptInside = new List<BookStallImage>();
            }
            else if (request.RemoveInsideBookImages is { Count: > 0 })
            {
                var drop = request.RemoveInsideBookImages.Select(u => u.Trim()).ToHashSet();
                keptInside = keptInside.Where(i => !drop.Contains(i.Url)).ToList();
            }
            if (keptInside.Count + newInside.Count > MaxInsideImages)
            {
                throw new InvalidOperationException($"A book can have at most {MaxInsideImages} inside book images ({keptInside.Count} already added)");
            }

            // Every file sits straight under coaching/BookStall (the storage service adds the one "/" between folder and name).
            // Books share that folder, so a name that is already taken gets a short suffix instead of overwriting the other file
            var folder = BookFolder;
            var taken = new HashSet<string>(StringComparer.Ordinal);
            async Task<string> NameAsync(string fileName)
            {
                var name = SafeName(fileName);
                while (taken.Contains($"{folder}/{name}") || await _repository.IsKeyUsedAsync($"{folder}/{name}", exceptBookId: null))
                {
                    var stem = Path.GetFileNameWithoutExtension(SafeName(fileName));
                    name = $"{stem}_{Guid.NewGuid().ToString("N")[..6]}{Path.GetExtension(name)}";
                }
                taken.Add($"{folder}/{name}");
                return name;
            }

            // Cover image
            if (request.Image is { Length: > 0 })
            {
                var (url, key) = await _fileStorageService.UploadImageAsync(request.Image, folder, await NameAsync(request.Image.FileName));
                uploaded.Add(key);
                removed.Add(book.ImageKey ?? "");
                (book.ImageUrl, book.ImageKey) = (url, key);
            }
            else if (request.RemoveImage == true)
            {
                removed.Add(book.ImageKey ?? "");
                (book.ImageUrl, book.ImageKey) = (null, null);
            }

            // PDF
            if (request.File is { Length: > 0 })
            {
                var name = Path.GetFileName(request.File.FileName);
                var (url, key) = await _fileStorageService.UploadPdfAsync(request.File, folder, await NameAsync(name));
                uploaded.Add(key);
                removed.Add(book.FileKey ?? "");
                (book.FileUrl, book.FileKey, book.FileName) = (url, key, name);
            }
            else if (request.RemoveFile == true)
            {
                removed.Add(book.FileKey ?? "");
                (book.FileUrl, book.FileKey, book.FileName) = (null, null, null);
            }

            // Paid / Sale samples
            if (request.SampleFrontImage is { Length: > 0 })
            {
                var (url, key) = await _fileStorageService.UploadImageAsync(request.SampleFrontImage, folder, await NameAsync("front_" + request.SampleFrontImage.FileName));
                uploaded.Add(key);
                removed.Add(book.SampleFrontImageKey ?? "");
                (book.SampleFrontImageUrl, book.SampleFrontImageKey) = (url, key);
            }
            else if (request.RemoveSampleFrontImage == true || !hasSamples)
            {
                removed.Add(book.SampleFrontImageKey ?? "");
                (book.SampleFrontImageUrl, book.SampleFrontImageKey) = (null, null);
            }

            removed.AddRange(book.InsideBookImages.Where(i => !keptInside.Contains(i)).Select(i => i.Key));
            var index = keptInside.Count;
            foreach (var file in newInside)
            {
                index++;
                var (url, key) = await _fileStorageService.UploadImageAsync(file, folder, await NameAsync($"inside_{index}_{file.FileName}"));
                uploaded.Add(key);
                keptInside.Add(new BookStallImage { Url = url, Key = key });
            }
            book.InsideBookImages = keptInside;
        }

        // ================================================================ Books (list / detail)

        private static readonly Dictionary<string, Func<BookStallBook, string?>> BookSearchFields = new()
        {
            ["title"] = b => b.Title,
            ["description"] = b => b.Description,
            ["filename"] = b => b.FileName,
            ["bookstalltype"] = b => b.BookStallType
        };
        private static readonly string[] DefaultBookSearchFields = { "title", "description" };

        public async Task<PagedResult<BookStallBook>> SearchBooksAsync(string userId, bool isAdmin, BookStallSearchRequest? request)
        {
            var books = await _repository.GetBooksAsync();

            if (!string.IsNullOrWhiteSpace(request?.BookStallType))
            {
                var type = Constants.BookStallTypes.Normalize(request.BookStallType)
                    ?? throw new InvalidOperationException(Constants.BookStallTypes.InvalidMessage);
                books = books.Where(b => b.BookStallType == type).ToList();
            }
            if (!string.IsNullOrWhiteSpace(request?.FolderId))
            {
                var folderId = request.FolderId.Trim();
                books = books.Where(b => b.FolderId == folderId).ToList();
            }
            if (!string.IsNullOrWhiteSpace(request?.SubFolderId))
            {
                var subtree = await _folderService.GetSubtreeIdsAsync(request.SubFolderId.Trim());
                books = books.Where(b => b.SubFolderId != null && subtree.Contains(b.SubFolderId)).ToList();
            }

            var filtered = TextSearchHelper.ApplyFilter(books, request?.SearchTerm, null, BookSearchFields, DefaultBookSearchFields);
            var page = PagingHelper.ToPagedResult(filtered, request?.PageNumber ?? 1, request?.PageSize ?? 10);
            await FillFolderNamesAsync(page.Items);
            if (!isAdmin)
            {
                await ApplyStudentViewAsync(page.Items, userId);
            }
            return page;
        }

        public async Task<BookStallBook> GetBookAsync(string id, string userId, bool isAdmin)
        {
            var book = await _repository.GetBookByIdAsync(id) ?? throw new KeyNotFoundException("Book not found");
            await FillFolderNamesAsync(new List<BookStallBook> { book });
            if (!isAdmin)
            {
                await ApplyStudentViewAsync(new List<BookStallBook> { book }, userId);
            }
            return book;
        }

        // A student sees every book, but the PDF link only when they may open it: Free, or an order whose payment the admin verified.
        // Their latest order for the book comes with it (status, courier details)
        private async Task ApplyStudentViewAsync(List<BookStallBook> books, string userId)
        {
            var orders = await _repository.GetOrdersByUserAsync(userId);
            foreach (var book in books)
            {
                var mine = orders.Where(o => o.BookId == book.Id).ToList();
                var unlocked = book.BookStallType == Constants.BookStallTypes.Free
                    || mine.Any(o => Constants.BookOrderStatuses.Unlocked.Contains(o.Status));
                book.HasAccess = unlocked;
                if (!unlocked)
                {
                    book.FileUrl = null;
                }
                var latest = mine.OrderByDescending(o => o.CreatedAt).FirstOrDefault();
                if (latest != null)
                {
                    latest.Payments = new List<EnrollmentPayment>();   // the list view doesn't need the screenshots
                }
                book.MyOrder = latest;
            }
        }

        private async Task FillFolderNamesAsync(List<BookStallBook> books)
        {
            if (books.Count == 0)
            {
                return;
            }
            var names = await _folderService.GetNodeNamesAsync(books.SelectMany(b => new[] { b.FolderId, b.SubFolderId }));
            var paths = await _folderService.GetSubFolderPathsAsync(books.Select(b => b.SubFolderId));
            foreach (var book in books)
            {
                book.FolderName = book.FolderId != null ? names.GetValueOrDefault(book.FolderId) : null;
                book.SubFolderName = book.SubFolderId != null ? names.GetValueOrDefault(book.SubFolderId) : null;
                book.SubFolderPath = book.SubFolderId != null ? paths.GetValueOrDefault(book.SubFolderId) : null;
            }
        }

        // ================================================================ Orders (student)

        public async Task<BookStallOrder> PlaceOrderAsync(string userId, string bookId, BookStallOrderRequest request)
        {
            var book = await _repository.GetBookByIdAsync(bookId) ?? throw new KeyNotFoundException("Book not found");
            if (book.BookStallType == Constants.BookStallTypes.Free)
            {
                throw new InvalidOperationException("This book is free - no payment is needed");
            }
            if (book.Amount <= 0)
            {
                throw new InvalidOperationException("This book's price hasn't been set yet, so it can't be ordered");
            }

            // Which order this payment goes to: a rejected one is paid again; otherwise a new one
            var mine = (await _repository.GetOrdersByUserAsync(userId)).Where(o => o.BookId == book.Id).ToList();
            BookStallOrder? order;
            if (book.BookStallType == Constants.BookStallTypes.Paid)
            {
                order = mine.FirstOrDefault();
                if (order != null && Constants.BookOrderStatuses.Unlocked.Contains(order.Status))
                {
                    throw new InvalidOperationException("You have already bought this book");
                }
            }
            else
            {
                order = mine.Where(o => Constants.BookOrderStatuses.Closed.Contains(o.Status)).OrderByDescending(o => o.CreatedAt).FirstOrDefault();
                if (mine.Any(o => Constants.BookOrderStatuses.Open.Contains(o.Status) && o.Status != Constants.BookOrderStatuses.Pending))
                {
                    throw new InvalidOperationException("Your order for this book is already being processed");
                }
            }
            // An order waiting for verification takes another payment only while part of the price is still unpaid (paying in parts)
            var waiting = mine.FirstOrDefault(o => o.Status == Constants.BookOrderStatuses.Pending);
            if (waiting != null)
            {
                if (waiting.PendingAmount <= 0)
                {
                    throw new InvalidOperationException("Your payment for this book is waiting for the Admin's verification");
                }
                order = waiting;
            }

            var file = request.File;
            if (file == null || file.Length == 0)
            {
                throw new InvalidOperationException(Constants.Messages.PaymentScreenshotRequired);
            }
            var extension = Path.GetExtension(file.FileName).ToLowerInvariant();
            if (!ImageExtensions.Contains(extension))
            {
                throw new InvalidOperationException(Constants.Messages.PaymentScreenshotInvalidType);
            }
            if (file.Length > MaxScreenshotSize)
            {
                throw new InvalidOperationException(Constants.Messages.PaymentScreenshotTooLarge);
            }

            var user = await _userRepository.GetByIdAsync(userId) ?? throw new KeyNotFoundException(Constants.Messages.UserNotFound);

            // Same rules as a course / syllabus payment: 6-35 letters or digits, upper case, never used for another payment
            var reference = (request.TransactionReference ?? "").Trim().ToUpperInvariant();
            if (reference.Length < 6 || reference.Length > 35 || !reference.All(char.IsLetterOrDigit))
            {
                throw new InvalidOperationException(Constants.Messages.TransactionReferenceInvalid);
            }
            var bookOwner = await _repository.GetOrderByTransactionReferenceAsync(reference);
            if (await _enrollmentRepository.GetByTransactionReferenceAsync(reference) != null
                || await _syllabusWiseRepository.GetPaymentByTransactionReferenceAsync(reference) != null
                || (bookOwner != null && bookOwner.Id != order?.Id)
                || (order != null && order.Payments.Any(p => p.Counted && p.TransactionReference == reference)))
            {
                throw new InvalidOperationException(Constants.Messages.TransactionReferenceInUse);
            }

            if (request.Amount == null || request.Amount <= 0)
            {
                throw new InvalidOperationException("Enter the amount paid, as shown in the screenshot");
            }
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

            // Contact / delivery details: what the request sends, else the student's profile. Kept for Paid and Sale books alike;
            // a Sale book has to be couriered, so it must end up with an address and pincode
            var isSaleBook = book.BookStallType == Constants.BookStallTypes.Sale;
            var deliveryName = Clean(request.DeliveryName) ?? Clean($"{user.FirstName} {user.LastName}");
            var deliveryPhone = Clean(request.DeliveryPhone) ?? Clean(user.PhoneNumber);
            var deliveryAddress = Clean(request.DeliveryAddress) ?? Clean(user.Address);
            var deliveryPincode = Clean(request.DeliveryPincode) ?? Clean(user.Pincode);
            if (isSaleBook && (deliveryAddress == null || deliveryPincode == null))
            {
                throw new InvalidOperationException("Enter the delivery address and pincode");
            }
            if (deliveryAddress?.Length > 250)
            {
                throw new InvalidOperationException("Delivery address must not exceed 250 characters");
            }
            if (deliveryName?.Length > 100)
            {
                throw new InvalidOperationException("Delivery name must not exceed 100 characters");
            }
            if (deliveryPincode != null && (deliveryPincode.Length != 6 || !deliveryPincode.All(char.IsDigit) || deliveryPincode[0] == '0'))
            {
                throw new InvalidOperationException("Pincode must be 6 digits");
            }
            if (deliveryPhone != null && (deliveryPhone.Length != 10 || !deliveryPhone.All(char.IsDigit)))
            {
                throw new InvalidOperationException("Phone number must be 10 digits");
            }
            if (isSaleBook && deliveryPhone == null)
            {
                throw new InvalidOperationException("Phone number must be 10 digits");
            }

            // One file per payment, named after the student, so a later upload never overwrites an earlier one
            // Counted over all of this student's orders for the book, so a later order never reuses an earlier screenshot's name
            var count = mine.Sum(o => o.Payments.Count);
            var rawName = $"{user.FirstName}_{user.LastName}_{user.ApplicationNo}_{book.Id}".Trim('_');
            var safeName = new string(rawName.Select(c => char.IsLetterOrDigit(c) || c == '-' || c == '_' ? c : '_').ToArray());
            var (url, key) = await _fileStorageService.UploadImageAsync(file, PaymentFolder, $"{safeName}_{count + 1}{extension}");

            var isNew = order == null;
            order ??= new BookStallOrder
            {
                UserId = userId,
                BookId = book.Id,
                BookTitle = book.Title,
                BookStallType = book.BookStallType,
                Amount = book.Amount
            };
            order.Payments.Add(new EnrollmentPayment
            {
                Amount = Math.Round(request.Amount.Value, 2, MidpointRounding.AwayFromZero),
                TransactionReference = reference,
                TransactionDate = paidOn,
                Screenshot = url,
                ScreenshotKey = key,
                UploadedAt = DateTime.UtcNow
            });
            order.PaymentMethod = Clean(request.PaymentMethod) ?? order.PaymentMethod;
            order.TransactionReference = reference;
            order.PaymentScreenshot = url;
            order.Status = Constants.BookOrderStatuses.Pending;
            order.RejectReason = null;
            order.VerifiedAt = null;
            order.VerifiedByAdminId = null;
            (order.DeliveryName, order.DeliveryPhone, order.DeliveryAddress, order.DeliveryPincode) =
                (deliveryName, deliveryPhone, deliveryAddress, deliveryPincode);

            try
            {
                if (isNew)
                {
                    await _repository.CreateOrderAsync(order);
                }
                else
                {
                    await _repository.UpdateOrderAsync(order);
                }
            }
            catch (MongoDB.Driver.MongoWriteException ex) when (ex.WriteError?.Category == MongoDB.Driver.ServerErrorCategory.DuplicateKey)
            {
                // Two uploads at the same moment: the other one won
                await _fileStorageService.DeleteAsync(key);
                throw new InvalidOperationException("Your payment for this book is waiting for the Admin's verification");
            }

            order.BookImageUrl = book.ImageUrl;
            return order;
        }

        public async Task<List<BookStallOrder>> GetMyOrdersAsync(string userId)
        {
            var orders = await _repository.GetOrdersByUserAsync(userId);
            await FillBookImagesAsync(orders);
            return orders;
        }

        public async Task<BookStallOrder> GetOrderAsync(string id, string userId, bool isAdmin)
        {
            var order = await _repository.GetOrderByIdAsync(id);
            // A student asking for someone else's order gets the same answer as for one that doesn't exist
            if (order == null || (!isAdmin && order.UserId != userId))
            {
                throw new KeyNotFoundException("Order not found");
            }
            await FillBookImagesAsync(new List<BookStallOrder> { order });
            if (isAdmin)
            {
                await FillStudentsAsync(new List<BookStallOrder> { order });
            }
            return order;
        }

        // ================================================================ Orders (admin)

        public async Task<PagedResult<BookStallOrder>> SearchOrdersAsync(BookStallOrderSearchRequest? request)
        {
            var orders = await _repository.GetOrdersAsync();

            if (!string.IsNullOrWhiteSpace(request?.Status) && !request.Status.Trim().Equals("all", StringComparison.OrdinalIgnoreCase))
            {
                var status = Constants.BookOrderStatuses.Normalize(request.Status)
                    ?? throw new InvalidOperationException(AllowedMessage(Constants.BookOrderStatuses.All));
                orders = orders.Where(o => o.Status == status).ToList();
            }
            if (!string.IsNullOrWhiteSpace(request?.BookStallType))
            {
                var type = Constants.BookStallTypes.Normalize(request.BookStallType)
                    ?? throw new InvalidOperationException(Constants.BookStallTypes.InvalidMessage);
                orders = orders.Where(o => o.BookStallType == type).ToList();
            }
            if (!string.IsNullOrWhiteSpace(request?.BookId))
            {
                orders = orders.Where(o => o.BookId == request.BookId.Trim()).ToList();
            }
            if (!string.IsNullOrWhiteSpace(request?.UserId))
            {
                orders = orders.Where(o => o.UserId == request.UserId.Trim()).ToList();
            }

            // The search covers the student's details, so they are looked up for every order before searching
            await FillStudentsAsync(orders);
            var term = request?.SearchTerm?.Trim();
            if (!string.IsNullOrEmpty(term))
            {
                bool Has(string? v) => v != null && v.Contains(term, StringComparison.OrdinalIgnoreCase);
                orders = orders.Where(o => Has(o.BookTitle) || Has(o.StudentName) || Has(o.ApplicationNo) || Has(o.StudentEmail)
                    || Has(o.StudentPhone) || Has(o.TransactionReference) || Has(o.CourierNumber)).ToList();
            }

            var page = PagingHelper.ToPagedResult(orders, request?.PageNumber ?? 1, request?.PageSize ?? 10);
            await FillBookImagesAsync(page.Items);
            return page;
        }

        public async Task<BookStallOrder> UpdateOrderStatusAsync(string id, BookStallOrderStatusRequest request, string adminUserId)
        {
            var order = await _repository.GetOrderByIdAsync(id) ?? throw new KeyNotFoundException("Order not found");
            var isSale = order.BookStallType == Constants.BookStallTypes.Sale;

            var status = Constants.BookOrderStatuses.Normalize(request.Status)
                ?? throw new InvalidOperationException(AllowedMessage(isSale ? Constants.BookOrderStatuses.All : Constants.BookOrderStatuses.ForPaid));
            if (!isSale && !Constants.BookOrderStatuses.ForPaid.Contains(status))
            {
                throw new InvalidOperationException("A Paid book isn't shipped, so its order can only be " +
                    string.Join(", ", Constants.BookOrderStatuses.ForPaid.Select(Constants.BookOrderStatuses.Label)));
            }

            var current = order.Status;
            // Delivered is confirmed by the student in the app (PUT orders/{id}/delivered), never set by the admin.
            // Processing is no longer a step: an approved order goes straight to Packed
            if (status != current && status == Constants.BookOrderStatuses.Delivered)
            {
                throw new InvalidOperationException("Only the student can mark the order as Delivered, from the mobile app after receiving the book");
            }
            if (status != current && status == Constants.BookOrderStatuses.Processing)
            {
                throw new InvalidOperationException("Processing is not a step any more - after the payment is approved, mark the order as Packed");
            }
            // Courier details: Sale only; checked and kept even when the status doesn't change (to correct them)
            if (!isSale && (!string.IsNullOrWhiteSpace(request.CourierLink) || !string.IsNullOrWhiteSpace(request.CourierNumber)))
            {
                throw new InvalidOperationException("Courier details are only for Sale books");
            }
            if (request.CourierLink != null)
            {
                order.CourierLink = CleanLink(request.CourierLink);
            }
            if (request.CourierNumber != null)
            {
                var number = Clean(request.CourierNumber);
                if (number?.Length > 50)
                {
                    throw new InvalidOperationException("Courier number must not exceed 50 characters");
                }
                order.CourierNumber = number;
            }

            if (status != current)
            {
                EnsureTransition(order, current, status);
            }

            var now = DateTime.UtcNow;
            switch (status)
            {
                case Constants.BookOrderStatuses.Verified when status != current:
                    // Like a syllabus payment: approved only once what was uploaded adds up to the price
                    var uploadedTotal = order.Payments.Sum(p => p.Amount);
                    if (uploadedTotal < order.Amount)
                    {
                        throw new InvalidOperationException(
                            $"Only {uploadedTotal:0.##} of {order.Amount:0.##} has been paid - {order.Amount - uploadedTotal:0.##} is still pending, so this can't be approved yet");
                    }
                    order.VerifiedAt = now;
                    order.VerifiedByAdminId = adminUserId;
                    order.RejectReason = null;
                    order.RejectedAt = null;
                    // A payment rejected earlier that the admin now accepts counts again
                    order.Payments.ForEach(p => { p.Counted = true; p.RejectedAt = null; });
                    break;
                case Constants.BookOrderStatuses.Rejected when status != current:
                    order.RejectReason = Clean(request.RejectReason);
                    if (order.RejectReason?.Length > 500)
                    {
                        throw new InvalidOperationException("Reject reason must not exceed 500 characters");
                    }
                    order.RejectedAt = now;
                    order.VerifiedAt = null;
                    order.VerifiedByAdminId = null;
                    // Rejected payments no longer count, and their transaction ID may be sent again for this order
                    order.Payments.Where(p => p.Counted).ToList().ForEach(p => { p.Counted = false; p.RejectedAt = now; });
                    break;
                case Constants.BookOrderStatuses.Cancelled when status != current:
                    order.CancelReason = Clean(request.CancelReason);
                    if (order.CancelReason?.Length > 500)
                    {
                        throw new InvalidOperationException("Cancel reason must not exceed 500 characters");
                    }
                    order.CancelledAt = now;
                    // A cancelled order gives no access; its payments no longer count (the student may order again)
                    order.Payments.Where(p => p.Counted).ToList().ForEach(p => { p.Counted = false; p.RejectedAt = now; });
                    break;
                case Constants.BookOrderStatuses.Processing when status != current:
                    order.ProcessingAt = now;
                    break;
                case Constants.BookOrderStatuses.Packed when status != current:
                    order.PackedAt = now;
                    break;
                case Constants.BookOrderStatuses.Shipped:
                    if (string.IsNullOrWhiteSpace(order.CourierLink) && string.IsNullOrWhiteSpace(order.CourierNumber))
                    {
                        throw new InvalidOperationException("Enter the courier link or courier number to mark the order as Shipped");
                    }
                    if (status != current)
                    {
                        order.ShippedAt = now;
                    }
                    break;
                case Constants.BookOrderStatuses.Delivered when status != current:
                    order.DeliveredAt = now;
                    break;
            }
            order.Status = status;
            await _repository.UpdateOrderAsync(order);

            // The student hears about every change (and about corrected courier details) unless sendPush is false
            var courierChanged = request.CourierLink != null || request.CourierNumber != null;
            order.SendPush = request.SendPush != false && (status != current || (status == Constants.BookOrderStatuses.Shipped && courierChanged));
            order.PushStatus = Constants.PushStatuses.None;
            if (order.SendPush == true)
            {
                (order.PushStatus, order.PushMessage) = await NotifyAsync(order);
            }

            await FillBookImagesAsync(new List<BookStallOrder> { order });
            await FillStudentsAsync(new List<BookStallOrder> { order });
            return order;
        }

        // The same refund flow as a course enrollment and a syllabus payment (RefundHelper): the admin sends the excess back,
        // then records it here with the refund's transaction reference. Completed pushes the student unless sendPush is false
        public async Task<BookStallOrder> UpdateOrderRefundAsync(string orderId, RefundStatusRequest request, string? adminUserId)
        {
            var order = await _repository.GetOrderByIdAsync(orderId)
                ?? throw new KeyNotFoundException("Order not found");

            var completed = RefundHelper.Apply(order, request, adminUserId);
            order.UpdatedAt = DateTime.UtcNow;
            await _repository.UpdateOrderAsync(order);

            order.SendPush = completed && request?.SendPush != false;
            order.PushStatus = Constants.PushStatuses.None;
            if (order.SendPush == true)
            {
                var refunded = order.RefundedAmount ?? 0;
                (order.PushStatus, order.PushMessage) = await _pushNotifier.SendAsync(new[] { order.UserId }, "Refund completed",
                    $"Your excess payment of {RefundHelper.Rupees(refunded)} for the book {order.BookTitle} has been successfully refunded.",
                    new Dictionary<string, string>
                    {
                        ["type"] = "refundCompleted",
                        ["orderId"] = order.Id,
                        ["bookId"] = order.BookId,
                        ["refundedAmount"] = refunded.ToString("0.##")
                    });
            }

            await FillBookImagesAsync(new List<BookStallOrder> { order });
            await FillStudentsAsync(new List<BookStallOrder> { order });
            return order;
        }

        // What the admin may move a Sale order to, from each status, one step at a time:
        // payment verification (Approved / Rejected) -> Packed -> Shipped. Rejected / Cancelled only before it ships;
        // Delivered is the student's to confirm. "Processing" orders from before keep a way forward (Packed)
        private static readonly Dictionary<string, string[]> SaleAdminSteps = new()
        {
            [Constants.BookOrderStatuses.Pending] = new[] { Constants.BookOrderStatuses.Verified, Constants.BookOrderStatuses.Rejected, Constants.BookOrderStatuses.Cancelled },
            [Constants.BookOrderStatuses.Rejected] = new[] { Constants.BookOrderStatuses.Verified, Constants.BookOrderStatuses.Cancelled },
            [Constants.BookOrderStatuses.Verified] = new[] { Constants.BookOrderStatuses.Packed, Constants.BookOrderStatuses.Rejected, Constants.BookOrderStatuses.Cancelled },
            [Constants.BookOrderStatuses.Processing] = new[] { Constants.BookOrderStatuses.Packed, Constants.BookOrderStatuses.Rejected, Constants.BookOrderStatuses.Cancelled },
            [Constants.BookOrderStatuses.Packed] = new[] { Constants.BookOrderStatuses.Shipped, Constants.BookOrderStatuses.Rejected, Constants.BookOrderStatuses.Cancelled },
            [Constants.BookOrderStatuses.Shipped] = Array.Empty<string>(),
            [Constants.BookOrderStatuses.Delivered] = Array.Empty<string>(),
        };

        // Paid: any of Pending / Verified / Rejected / Cancelled. Sale: the steps above.
        // A cancelled order stays cancelled (the student can order again, which reopens it as Pending)
        private static void EnsureTransition(BookStallOrder order, string from, string to)
        {
            if (order.Payments.Count == 0 && to != Constants.BookOrderStatuses.Pending)
            {
                throw new InvalidOperationException("The student hasn't uploaded a payment for this order");
            }
            string L(string s) => Constants.BookOrderStatuses.Label(s);
            if (from == Constants.BookOrderStatuses.Cancelled)
            {
                throw new InvalidOperationException("This order was cancelled - the student has to place it again");
            }
            if (order.BookStallType != Constants.BookStallTypes.Sale)
            {
                return;
            }

            var allowed = SaleAdminSteps.GetValueOrDefault(from) ?? Array.Empty<string>();
            if (!allowed.Contains(to))
            {
                if (from == Constants.BookOrderStatuses.Shipped)
                {
                    throw new InvalidOperationException("The order has been shipped - the student confirms delivery from the app. Only the courier details can still be corrected");
                }
                if (from == Constants.BookOrderStatuses.Delivered)
                {
                    throw new InvalidOperationException("The order has been delivered - its status can't change any more");
                }
                throw new InvalidOperationException($"An order that is {L(from)} can only be changed to: {string.Join(", ", allowed.Select(L))}");
            }
        }

        public async Task<BookStallOrder> ConfirmDeliveryAsync(string orderId, string userId)
        {
            var order = await _repository.GetOrderByIdAsync(orderId);
            // Someone else's order answers the same as one that doesn't exist
            if (order == null || order.UserId != userId)
            {
                throw new KeyNotFoundException("Order not found");
            }
            if (order.BookStallType != Constants.BookStallTypes.Sale)
            {
                throw new InvalidOperationException("Only a printed (Sale) book is delivered");
            }
            if (order.Status == Constants.BookOrderStatuses.Delivered)
            {
                throw new InvalidOperationException("You have already confirmed this delivery");
            }
            if (order.Status != Constants.BookOrderStatuses.Shipped)
            {
                throw new InvalidOperationException("You can confirm delivery once the book has been shipped");
            }

            order.Status = Constants.BookOrderStatuses.Delivered;
            order.DeliveredAt = DateTime.UtcNow;
            await _repository.UpdateOrderAsync(order);
            await FillBookImagesAsync(new List<BookStallOrder> { order });
            return order;
        }

        private Task<(string Status, string? Message)> NotifyAsync(BookStallOrder order)
        {
            var title = order.BookTitle;
            var body = order.Status switch
            {
                Constants.BookOrderStatuses.Verified => $"Your payment for {title} has been verified successfully.",
                Constants.BookOrderStatuses.Rejected => $"Your payment for {title} was rejected. Please check the payment details." +
                    (order.RejectReason != null ? $" Reason: {order.RejectReason}" : ""),
                Constants.BookOrderStatuses.Processing => $"Your order for {title} is being processed.",
                Constants.BookOrderStatuses.Packed => $"Your book {title} has been packed and is ready for shipping.",
                Constants.BookOrderStatuses.Shipped => $"Your book {title} has been shipped." +
                    (order.CourierNumber != null ? $" Tracking number: {order.CourierNumber}" : ""),
                Constants.BookOrderStatuses.Delivered => $"Your book {title} has been delivered successfully.",
                Constants.BookOrderStatuses.Cancelled => $"Your order for {title} has been cancelled." +
                    (order.CancelReason != null ? $" Reason: {order.CancelReason}" : ""),
                _ => $"Your payment for {title} is waiting for verification."
            };
            var heading = Constants.BookOrderStatuses.Label(order.Status);
            return _pushNotifier.SendAsync(new[] { order.UserId }, heading, body, new Dictionary<string, string>
            {
                ["type"] = "bookStallOrderStatus",
                ["orderId"] = order.Id,
                ["bookId"] = order.BookId,
                ["bookStallType"] = order.BookStallType,
                ["status"] = order.Status,
                ["statusLabel"] = Constants.BookOrderStatuses.Label(order.Status),
                ["courierLink"] = order.CourierLink ?? "",
                ["courierNumber"] = order.CourierNumber ?? ""
            });
        }

        private async Task FillBookImagesAsync(List<BookStallOrder> orders)
        {
            var books = (await _repository.GetBooksByIdsAsync(orders.Select(o => o.BookId))).ToDictionary(b => b.Id);
            foreach (var order in orders)
            {
                order.BookImageUrl = books.GetValueOrDefault(order.BookId)?.ImageUrl;
            }
        }

        private async Task FillStudentsAsync(List<BookStallOrder> orders)
        {
            var users = new Dictionary<string, User?>();
            foreach (var userId in orders.Select(o => o.UserId).Distinct())
            {
                users[userId] = await _userRepository.GetByIdAsync(userId);
            }
            foreach (var order in orders)
            {
                var user = users.GetValueOrDefault(order.UserId);
                order.StudentName = user == null ? "(deleted user)" : $"{user.FirstName} {user.LastName}".Trim();
                order.ApplicationNo = user?.ApplicationNo;
                order.StudentEmail = user?.Email;
                order.StudentPhone = user?.PhoneNumber;
            }
        }

        // ================================================================ Helpers

        private static IEnumerable<string> AllKeys(BookStallBook book) =>
            new[] { book.ImageKey, book.FileKey, book.SampleFrontImageKey }
                .Concat(book.InsideBookImages.Select(i => i.Key))
                .Where(k => !string.IsNullOrWhiteSpace(k))!;

        private static string AllowedMessage(IEnumerable<string> statuses) =>
            "status must be one of: " + string.Join(", ", statuses.Select(s => $"{s} ({Constants.BookOrderStatuses.Label(s)})"));

        private static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

        // "" clears it; otherwise an absolute http(s) URL
        private static string? CleanLink(string value)
        {
            var link = value.Trim();
            if (link.Length == 0)
            {
                return null;
            }
            if (link.Length > 500 || !Uri.TryCreate(link, UriKind.Absolute, out var uri)
                || (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
            {
                throw new InvalidOperationException("courierLink must be a valid http/https URL");
            }
            return link;
        }

        private static string SafeName(string fileName)
        {
            var name = Path.GetFileName(fileName);
            var safe = new string(name.Select(c => char.IsLetterOrDigit(c) || c is '.' or '-' or '_' ? c : '_').ToArray());
            return string.IsNullOrWhiteSpace(safe) ? "file" : safe;
        }

        private static void ValidateImage(IFormFile file, string label)
        {
            if (!ImageExtensions.Contains(Path.GetExtension(file.FileName).ToLowerInvariant()))
            {
                throw new InvalidOperationException($"{label}: only JPG, PNG or WEBP images are allowed");
            }
            if (file.Length > MaxImageSize)
            {
                throw new InvalidOperationException($"{label} must not exceed 5 MB");
            }
        }

        private static void ValidatePdf(IFormFile file)
        {
            if (!string.Equals(Path.GetExtension(file.FileName), ".pdf", StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException("The book file must be a PDF");
            }
            if (file.Length > MaxPdfSize)
            {
                throw new InvalidOperationException("The book file must not exceed 50 MB");
            }
        }
    }
}
