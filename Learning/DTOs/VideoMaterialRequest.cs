using System.ComponentModel.DataAnnotations;

namespace LearningBackendAPI.DTOs
{
    public class VideoMaterialRequest
    {
        public string? Title { get; set; }
        // Module the mobile app opens from the push (free text). Update: leave out to keep it, send "" to clear it
        public string? ModuleName { get; set; }
        // true sends a push to the students who purchased the course (or syllabus) this belongs to
        public bool? SendPush { get; set; }

        [DisplayFormat(ConvertEmptyStringToNull = false)]
        public string? Description { get; set; }
        public string? CourseId { get; set; }
        public string? BatchId { get; set; }
        public string? YoutubeLink { get; set; }
        public string? MaterialToView { get; set; }
    }
}
