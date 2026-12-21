using LearningBackendAPI.Models;
using LearningBackendAPI.Utils;
using MongoDB.Driver;

namespace LearningBackendAPI.Repositories
{
    public interface IBookStallRepository
    {
        Task<List<BookStallBook>> GetBooksAsync();
        Task<BookStallBook?> GetBookByIdAsync(string id);
        Task<List<BookStallBook>> GetBooksByIdsAsync(IEnumerable<string> ids);
        Task<BookStallBook> CreateBookAsync(BookStallBook book);
        Task UpdateBookAsync(BookStallBook book);
        Task<bool> DeleteBookAsync(string id);
        /// <summary>Whether any book (other than exceptBookId) points to this S3 key: cover, PDF, front sample or an inside page.</summary>
        Task<bool> IsKeyUsedAsync(string key, string? exceptBookId);

        Task<List<BookStallOrder>> GetOrdersAsync();
        Task<List<BookStallOrder>> GetOrdersByUserAsync(string userId);
        Task<List<BookStallOrder>> GetOrdersByBookAsync(string bookId);
        Task<BookStallOrder?> GetOrderByIdAsync(string id);
        /// <summary>Any order that has (or had) a payment with this transaction ID.</summary>
        Task<BookStallOrder?> GetOrderByTransactionReferenceAsync(string transactionReference);
        Task CreateOrderAsync(BookStallOrder order);
        Task UpdateOrderAsync(BookStallOrder order);
    }

    public class BookStallRepository : IBookStallRepository
    {
        private readonly IMongoCollection<BookStallBook> _books;
        private readonly IMongoCollection<BookStallOrder> _orders;

        public BookStallRepository(IMongoDatabase database)
        {
            _books = database.GetCollection<BookStallBook>("BookStallBooks");
            _orders = database.GetCollection<BookStallOrder>("BookStallOrders");
        }

        // Called once at start-up
        public static void EnsureIndexes(IMongoDatabase database)
        {
            var orders = database.GetCollection<BookStallOrder>("BookStallOrders");
            // One order per student per Paid book, even if two uploads arrive at the same moment
            orders.Indexes.CreateOne(new CreateIndexModel<BookStallOrder>(
                Builders<BookStallOrder>.IndexKeys.Ascending(o => o.UserId).Ascending(o => o.BookId),
                new CreateIndexOptions<BookStallOrder>
                {
                    Name = "user_paidBook_unique",
                    Unique = true,
                    PartialFilterExpression = Builders<BookStallOrder>.Filter.Eq(o => o.BookStallType, Constants.BookStallTypes.Paid)
                }));
            orders.Indexes.CreateOne(new CreateIndexModel<BookStallOrder>(
                Builders<BookStallOrder>.IndexKeys.Ascending("payments.transactionReference")));
        }

        // Newest first
        public async Task<List<BookStallBook>> GetBooksAsync()
            => await _books.Find(_ => true).SortByDescending(b => b.Id).ToListAsync();

        public async Task<BookStallBook?> GetBookByIdAsync(string id)
            => await _books.Find(b => b.Id == id).FirstOrDefaultAsync();

        public async Task<List<BookStallBook>> GetBooksByIdsAsync(IEnumerable<string> ids)
        {
            var list = ids.Distinct().ToList();
            return list.Count == 0 ? new List<BookStallBook>() : await _books.Find(b => list.Contains(b.Id)).ToListAsync();
        }

        public async Task<BookStallBook> CreateBookAsync(BookStallBook book)
        {
            book.CreatedAt = DateTime.UtcNow;
            await _books.InsertOneAsync(book);
            return book;
        }

        public async Task UpdateBookAsync(BookStallBook book)
        {
            book.UpdatedAt = DateTime.UtcNow;
            await _books.ReplaceOneAsync(b => b.Id == book.Id, book);
        }

        public async Task<bool> DeleteBookAsync(string id)
            => (await _books.DeleteOneAsync(b => b.Id == id)).DeletedCount > 0;

        public async Task<bool> IsKeyUsedAsync(string key, string? exceptBookId)
        {
            var f = Builders<BookStallBook>.Filter;
            var filter = f.Or(
                f.Eq(b => b.ImageKey, key),
                f.Eq(b => b.FileKey, key),
                f.Eq(b => b.SampleFrontImageKey, key),
                f.ElemMatch(b => b.InsideBookImages, i => i.Key == key));
            if (!string.IsNullOrWhiteSpace(exceptBookId))
            {
                filter &= f.Ne(b => b.Id, exceptBookId);
            }
            return await _books.Find(filter).AnyAsync();
        }

        public async Task<List<BookStallOrder>> GetOrdersAsync()
            => await _orders.Find(_ => true).SortByDescending(o => o.Id).ToListAsync();

        public async Task<List<BookStallOrder>> GetOrdersByUserAsync(string userId)
            => await _orders.Find(o => o.UserId == userId).SortByDescending(o => o.Id).ToListAsync();

        public async Task<List<BookStallOrder>> GetOrdersByBookAsync(string bookId)
            => await _orders.Find(o => o.BookId == bookId).ToListAsync();

        public async Task<BookStallOrder?> GetOrderByIdAsync(string id)
            => await _orders.Find(o => o.Id == id).FirstOrDefaultAsync();

        public async Task<BookStallOrder?> GetOrderByTransactionReferenceAsync(string transactionReference)
            => await _orders.Find(Builders<BookStallOrder>.Filter.ElemMatch(o => o.Payments, p => p.TransactionReference == transactionReference))
                .FirstOrDefaultAsync();

        public async Task CreateOrderAsync(BookStallOrder order)
        {
            order.CreatedAt = DateTime.UtcNow;
            await _orders.InsertOneAsync(order);
        }

        public async Task UpdateOrderAsync(BookStallOrder order)
        {
            order.UpdatedAt = DateTime.UtcNow;
            await _orders.ReplaceOneAsync(o => o.Id == order.Id, order);
        }
    }
}
