using LearningBackendAPI.DTOs;
using LearningBackendAPI.Models;
using LearningBackendAPI.Repositories;
using LearningBackendAPI.Utils;

namespace LearningBackendAPI.Services
{
    public class CourseService : ICourseService
    {
        private readonly ICourseRepository _courseRepository;
        private readonly IPushNotifier _pushNotifier;
        private readonly IEnrollmentRepository _enrollmentRepository;

        public CourseService(ICourseRepository courseRepository, IPushNotifier pushNotifier, IEnrollmentRepository enrollmentRepository)
        {
            _enrollmentRepository = enrollmentRepository;
            _pushNotifier = pushNotifier;
            _courseRepository = courseRepository;
        }

        public async Task<Course> CreateCourseAsync(CourseRequest request)
        {
            // Handle null values with defaults
            var courseName = string.IsNullOrWhiteSpace(request.CourseName)
                ? ""
                : request.CourseName.Trim();

            var courseDescription = string.IsNullOrWhiteSpace(request.CourseDescription)
                ? ""
                : request.CourseDescription.Trim();

            // Check if course name already exists (only if not empty)
            if (!string.IsNullOrWhiteSpace(courseName) && courseName != "")
            {
                if (await _courseRepository.CourseNameExistsAsync(courseName))
                {
                    throw new InvalidOperationException("Course with this name already exists");
                }
            }

            // Required: leaving it out must not silently create a Free course
            if (request.CourseAmount == null)
            {
                throw new InvalidOperationException("Course amount is required (0 for a Free course, 1 or more for a Paid course)");
            }
            var courseAmount = ValidateAmount(request.CourseAmount.Value);

            var course = new Course
            {
                CourseName = courseName,
                CourseDescription = courseDescription,
                CourseAmount = courseAmount,
                CreatedAt = DateTime.UtcNow
            };

            var created = await _courseRepository.CreateAsync(course);

            created.SendPush = request.SendPush == true;
            created.PushStatus = Constants.PushStatuses.None;
            if (request.SendPush == true)
            {
                (created.PushStatus, created.PushMessage) = await _pushNotifier.SendAsync(null, "New course available",
                    $"{created.CourseName} is now available. Open the app to enroll.",
                    new Dictionary<string, string> { ["type"] = "newCourse", ["courseId"] = created.Id });
            }
            return created;
        }

        // 0 = Free course, 1 or more = Paid course. Nothing in between (e.g. 0.5) and nothing negative.
        private static decimal ValidateAmount(decimal amount)
        {
            if (amount < 0 || (amount > 0 && amount < 1))
            {
                throw new InvalidOperationException("Course amount must be 0 (Free course) or 1 and above (Paid course)");
            }
            return amount;
        }

        // courseType: "Paid" (amount above 0), "Free" (amount 0) or "All" / not passed (every course)
        public async Task<List<Course>> GetAllCoursesAsync(string? courseType = null)
        {
            var type = Constants.CourseTypes.Normalize(courseType);
            var courses = await _courseRepository.GetAllAsync();
            return type == Constants.CourseTypes.All
                ? courses
                : courses.Where(c => c.CourseType == type).ToList();
        }

        public async Task<Course> GetCourseByIdAsync(string id)
        {
            var course = await _courseRepository.GetByIdAsync(id);
            if (course == null)
            {
                throw new KeyNotFoundException("Course not found");
            }
            return course;
        }

        public async Task<Course> UpdateCourseAsync(string id, CourseRequest request)
        {
            var existingCourse = await _courseRepository.GetByIdAsync(id);
            if (existingCourse == null)
            {
                throw new KeyNotFoundException("Course not found");
            }

            // Update only if new values are provided
            if (!string.IsNullOrWhiteSpace(request.CourseName))
            {
                var newName = request.CourseName.Trim();

                // Check if new course name conflicts with another course
                if (existingCourse.CourseName != newName)
                {
                    if (await _courseRepository.CourseNameExistsAsync(newName))
                    {
                        throw new InvalidOperationException("Course with this name already exists");
                    }
                    existingCourse.CourseName = newName;
                }
            }

            if (request.CourseDescription != null)
            {
                existingCourse.CourseDescription = request.CourseDescription.Trim();
            }

            if (request.CourseAmount.HasValue)
            {
                existingCourse.CourseAmount = ValidateAmount(request.CourseAmount.Value);
            }

            existingCourse.UpdatedAt = DateTime.UtcNow;
            await _courseRepository.UpdateAsync(id, existingCourse);

            existingCourse.SendPush = request.SendPush == true;
            existingCourse.PushStatus = Constants.PushStatuses.None;
            if (request.SendPush == true)
            {
                // The students in this course (anyone not dropped)
                var studentIds = (await _enrollmentRepository.GetByCourseIdAsync(existingCourse.Id))
                    .Where(e => e.Status != Constants.EnrollmentStatuses.Dropped)
                    .Select(e => e.UserId).Distinct().ToList();
                if (studentIds.Count == 0)
                {
                    existingCourse.PushMessage = "No students are enrolled in this course yet";
                }
                else
                {
                    (existingCourse.PushStatus, existingCourse.PushMessage) = await _pushNotifier.SendAsync(studentIds, "Course updated",
                        $"{existingCourse.CourseName} has been updated. Open the app to see the details.",
                        new Dictionary<string, string> { ["type"] = "courseUpdated", ["courseId"] = existingCourse.Id });
                }
            }
            return existingCourse;
        }

        public async Task<bool> DeleteCourseAsync(string id)
        {
            var course = await _courseRepository.GetByIdAsync(id);
            if (course == null)
            {
                throw new KeyNotFoundException("Course not found");
            }

            return await _courseRepository.DeleteAsync(id);
        }
    }
}