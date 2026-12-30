using LearningBackendAPI.Models;
using LearningBackendAPI.Utils;
using MongoDB.Driver;

namespace LearningBackendAPI.Repositories
{
    public class SyllabusWiseRepository : ISyllabusWiseRepository
    {
        private readonly IMongoCollection<SyllabusWisePlan> _plans;
        private readonly IMongoCollection<SyllabusWisePayment> _payments;
        // The institute's time zone (LiveClass:TimeZone): the months of a student's access are counted on its calendar
        private readonly TimeZoneInfo _timeZone;

        public SyllabusWiseRepository(IMongoDatabase database, IConfiguration configuration)
        {
            _timeZone = ScheduleHelper.ResolveTimeZone(configuration["LiveClass:TimeZone"]);
            _plans = database.GetCollection<SyllabusWisePlan>("SyllabusWisePlans");
            _payments = database.GetCollection<SyllabusWisePayment>("SyllabusWisePayments");
        }

        public async Task<List<SyllabusWisePlan>> GetPlansAsync()
            // Newest first: _id (an ObjectId) grows with creation time
            => await _plans.Find(_ => true).SortByDescending(p => p.Id).ToListAsync();

        public async Task<SyllabusWisePlan?> GetPlanByIdAsync(string id)
            => await _plans.Find(p => p.Id == id).FirstOrDefaultAsync();

        public async Task<SyllabusWisePlan> CreatePlanAsync(SyllabusWisePlan plan)
        {
            plan.CreatedAt = DateTime.UtcNow;
            await _plans.InsertOneAsync(plan);
            return plan;
        }

        public async Task UpdatePlanAsync(SyllabusWisePlan plan)
        {
            plan.UpdatedAt = DateTime.UtcNow;
            await _plans.ReplaceOneAsync(p => p.Id == plan.Id, plan);
        }

        public async Task<bool> DeletePlanAsync(string id)
        {
            var result = await _plans.DeleteOneAsync(p => p.Id == id);
            return result.DeletedCount > 0;
        }

        public async Task<List<SyllabusWisePayment>> GetPaymentsAsync(string? userId = null)
        {
            var find = string.IsNullOrWhiteSpace(userId)
                ? _payments.Find(_ => true)
                : _payments.Find(p => p.UserId == userId);
            return await FillExpiryAsync(await find.SortByDescending(p => p.CreatedAt).ToListAsync());
        }

        public async Task<SyllabusWisePayment?> GetPaymentByIdAsync(string id)
            => await FillExpiryAsync(await _payments.Find(p => p.Id == id).FirstOrDefaultAsync());

        public async Task<SyllabusWisePayment?> GetPaymentAsync(string userId, string planId)
            => await FillExpiryAsync(await _payments.Find(p => p.UserId == userId && p.PlanId == planId).FirstOrDefaultAsync());

        public async Task<SyllabusWisePayment> CreatePaymentAsync(SyllabusWisePayment payment)
        {
            payment.CreatedAt = DateTime.UtcNow;
            await _payments.InsertOneAsync(payment);
            return (await FillExpiryAsync(payment))!;
        }

        public async Task UpdatePaymentAsync(SyllabusWisePayment payment)
        {
            payment.UpdatedAt = DateTime.UtcNow;
            await _payments.ReplaceOneAsync(p => p.Id == payment.Id, payment);
            await FillExpiryAsync(payment);
        }

        public async Task<SyllabusWisePayment?> GetPaymentByTransactionReferenceAsync(string transactionReference)
            => await _payments.Find(Builders<SyllabusWisePayment>.Filter.Or(
                Builders<SyllabusWisePayment>.Filter.Eq(p => p.TransactionReference, transactionReference),
                Builders<SyllabusWisePayment>.Filter.ElemMatch(p => p.Payments, e => e.TransactionReference == transactionReference))).FirstOrDefaultAsync();

        public async Task<List<SyllabusWisePayment>> GetVerifiedPaymentsAsync(string? userId = null)
        {
            var filter = Builders<SyllabusWisePayment>.Filter;
            var query = filter.Eq(p => p.PaymentStatus, Constants.PaymentStatuses.Verified);
            if (userId != null)
            {
                query &= filter.Eq(p => p.UserId, userId);
            }
            return (await FillExpiryAsync(await _payments.Find(query).ToListAsync())).Where(p => !p.IsExpired).ToList();
        }

        // Each student's access ends on their own date: worked out from the day they joined, never stored
        private async Task<List<SyllabusWisePayment>> FillExpiryAsync(List<SyllabusWisePayment> payments)
        {
            if (payments.Count == 0)
            {
                return payments;
            }
            var ids = payments.Select(p => p.PlanId).Distinct().ToList();
            var plans = (await _plans.Find(Builders<SyllabusWisePlan>.Filter.In(p => p.Id, ids)).ToListAsync()).ToDictionary(p => p.Id);
            foreach (var payment in payments)
            {
                plans.TryGetValue(payment.PlanId, out var plan);
                payment.ExpireAt = payment.AccessEnd(plan?.AccessMonths, plan?.ExpireAt, _timeZone);
            }
            return payments;
        }

        private async Task<SyllabusWisePayment?> FillExpiryAsync(SyllabusWisePayment? payment)
            => payment == null ? null : (await FillExpiryAsync(new List<SyllabusWisePayment> { payment }))[0];
    }
}
