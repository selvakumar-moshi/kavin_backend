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
        private readonly IFileStorageService _fileStorage;

        private const string ImageFolder = "coaching/Course";
        private const long MaxImageSizeInBytes = 5 * 1024 * 1024; // 5 MB
        private static readonly string[] ImageExtensions = { ".jpg", ".jpeg", ".png", ".webp" };

        public CourseService(ICourseRepository courseRepository, IPushNotifier pushNotifier, IEnrollmentRepository enrollmentRepository,
            IFileStorageService fileStorage)
        {
            _enrollmentRepository = enrollmentRepository;
            _pushNotifier = pushNotifier;
            _courseRepository = courseRepository;
            _fileStorage = fileStorage;
        }

        // Checked before anything is saved, so a bad image never leaves a half-made course
        private static void ValidateImage(IFormFile? file)
        {
            if (file == null) return;
            if (file.Length == 0)
                throw new InvalidOperationException("Course image is empty");
            if (!ImageExtensions.Contains(Path.GetExtension(file.FileName).ToLowerInvariant()))
                throw new InvalidOperationException("Only JPG, PNG, or WEBP images are allowed");
            if (file.Length > MaxImageSizeInBytes)
                throw new InvalidOperationException("Course image size must not exceed 5 MB");
        }

        // Stored as coaching/Course/<file name>. If another course already uses that name, a number is added (cake-1.jpg, cake-2.jpg ...)
        // so one course's upload never overwrites - or, on delete, removes - another course's image. Re-uploading the same name for
        // the same course replaces its image in place.
        private async Task<(string Url, string Key)> UploadImageAsync(IFormFile file, string? courseId = null)
        {
            var invalid = Path.GetInvalidFileNameChars();
            var fileName = new string(Path.GetFileName(file.FileName).Select(c => invalid.Contains(c) || c == ' ' ? '_' : c).ToArray());
            var baseName = Path.GetFileNameWithoutExtension(fileName);
            var extension = Path.GetExtension(fileName);

            var takenKeys = (await _courseRepository.GetAllAsync())
                .Where(c => c.Id != courseId && !string.IsNullOrEmpty(c.ImageKey))
                .Select(c => c.ImageKey!)
                .ToHashSet(StringComparer.OrdinalIgnoreCase);

            var name = fileName;
            for (var i = 1; takenKeys.Contains($"{ImageFolder}/{name}"); i++)
            {
                name = $"{baseName}-{i}{extension}";
            }
            return await _fileStorage.UploadImageAsync(file, ImageFolder, name);
        }

        // A file that can't be deleted from S3 must not block the course change - it is only an orphan
        private async Task DeleteImageAsync(string? key)
        {
            if (string.IsNullOrWhiteSpace(key)) return;
            try { await _fileStorage.DeleteAsync(key); } catch { }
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
            ValidateImage(request.Image);

            var course = new Course
            {
                CourseName = courseName,
                CourseDescription = courseDescription,
                CourseAmount = courseAmount,
                CreatedAt = DateTime.UtcNow
            };

            if (request.Image != null)
            {
                (course.ImageUrl, course.ImageKey) = await UploadImageAsync(request.Image);
            }

            Course created;
            try
            {
                created = await _courseRepository.CreateAsync(course);
            }
            catch
            {
                await DeleteImageAsync(course.ImageKey);
                throw;
            }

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

            ValidateImage(request.Image);
            var oldImageKey = existingCourse.ImageKey;
            var imageChanged = false;
            if (request.Image != null)
            {
                (existingCourse.ImageUrl, existingCourse.ImageKey) = await UploadImageAsync(request.Image, existingCourse.Id);
                imageChanged = true;
            }
            else if (request.RemoveImage == true && existingCourse.ImageKey != null)
            {
                existingCourse.ImageUrl = null;
                existingCourse.ImageKey = null;
                imageChanged = true;
            }

            existingCourse.UpdatedAt = DateTime.UtcNow;
            try
            {
                await _courseRepository.UpdateAsync(id, existingCourse);
            }
            catch
            {
                // Drop the one just uploaded - unless it went to the same path as the old image (that file is still in use)
                if (request.Image != null && existingCourse.ImageKey != oldImageKey) await DeleteImageAsync(existingCourse.ImageKey);
                throw;
            }
            // Same file name as before = the old file was overwritten in place, so there is nothing to delete
            if (imageChanged && existingCourse.ImageKey != oldImageKey) await DeleteImageAsync(oldImageKey);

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

            var deleted = await _courseRepository.DeleteAsync(id);
            if (deleted) await DeleteImageAsync(course.ImageKey);
            return deleted;
        }
    }
}