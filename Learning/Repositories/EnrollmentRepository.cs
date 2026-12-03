using LearningBackendAPI.Models;
using LearningBackendAPI.Utils;
using MongoDB.Driver;

namespace LearningBackendAPI.Repositories
{
    public class EnrollmentRepository : IEnrollmentRepository
    {
        private readonly IMongoCollection<Enrollment> _enrollments;

        public EnrollmentRepository(IMongoDatabase database)
        {
            _enrollments = database.GetCollection<Enrollment>("Enrollments");
        }

        public async Task<Enrollment> GetByIdAsync(string id)
        {
            return await _enrollments.Find(e => e.Id == id).FirstOrDefaultAsync();
        }

        public async Task<List<Enrollment>> GetAllAsync()
        {
            return await _enrollments.Find(_ => true).ToListAsync();
        }

        public async Task<List<Enrollment>> GetByUserIdAsync(string userId)
        {
            return await _enrollments.Find(e => e.UserId == userId).ToListAsync();
        }

        public async Task<List<Enrollment>> GetByCourseIdAsync(string courseId)
        {
            return await _enrollments.Find(e => e.CourseId == courseId).ToListAsync();
        }

        public async Task<Enrollment?> GetByTransactionReferenceAsync(string transactionReference)
        {
            var filter = Builders<Enrollment>.Filter.Or(
                Builders<Enrollment>.Filter.Eq(e => e.TransactionReference, transactionReference),
                Builders<Enrollment>.Filter.ElemMatch(e => e.Payments, p => p.TransactionReference == transactionReference));
            return await _enrollments.Find(filter).FirstOrDefaultAsync();
        }

        public async Task<bool> DeleteAsync(string id)
        {
            var result = await _enrollments.DeleteOneAsync(e => e.Id == id);
            return result.DeletedCount > 0;
        }

        public async Task<Enrollment> CreateAsync(Enrollment enrollment)
        {
            enrollment.CreatedAt = DateTime.UtcNow;
            await _enrollments.InsertOneAsync(enrollment);
            return enrollment;
        }

        public async Task UpdateAsync(string id, Enrollment enrollment)
        {
            enrollment.UpdatedAt = DateTime.UtcNow;
            await _enrollments.ReplaceOneAsync(e => e.Id == id, enrollment);
        }

        public async Task<bool> HasVerifiedEnrollmentAsync(string userId, string courseId)
        {
            var enrollment = await _enrollments
                .Find(e => e.UserId == userId && e.CourseId == courseId && e.Status == Constants.EnrollmentStatuses.Verified)
                .FirstOrDefaultAsync();
            return enrollment != null;
        }

        public async Task<List<string>> GetVerifiedCourseIdsAsync(string userId)
        {
            return await _enrollments
                .Find(e => e.UserId == userId && e.Status == Constants.EnrollmentStatuses.Verified)
                .Project(e => e.CourseId)
                .ToListAsync();
        }
    }
}
