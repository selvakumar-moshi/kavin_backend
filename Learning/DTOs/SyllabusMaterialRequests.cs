namespace LearningBackendAPI.DTOs
{
    // POST /api/SyllabusMaterial and PUT /api/SyllabusMaterial/{id} (form data)
    public class SyllabusMaterialRequest
    {
        public string? Title { get; set; }
        // Module the mobile app opens from the push (free text). Update: leave out to keep it, send "" to clear it
        public string? ModuleName { get; set; }
        // true sends a push to the students who purchased the course (or syllabus) this belongs to
        public bool? SendPush { get; set; }
        public string? Description { get; set; }
        // Ids from GET /api/Folder. SubFolderId is required when the folder has sub folders, and must be the deepest level
        public string? FolderId { get; set; }
        public string? SubFolderId { get; set; }
        // "study" (PDF), "video" (link) or "all" (PDF and link). Create: left out = "study". Update: left out keeps it
        public string? SyllabusType { get; set; }
        // http(s) link, e.g. a YouTube URL. Required for "video" and "all". Update: left out keeps it, "" clears it (study only)
        public string? Link { get; set; }
        // The PDF. Required for "study" and "all"; on update a new file replaces the old one
        public IFormFile? File { get; set; }
    }

    // POST /api/SyllabusMaterial/search (also GET with the same query-string fields)
    public class SyllabusMaterialSearchRequest
    {
        public string? SearchTerm { get; set; }
        public string? FolderId { get; set; }
        // A sub folder also matches materials filed in any sub folder below it
        public string? SubFolderId { get; set; }
        // "video" = materials with a link (video and all), "study" = materials with a PDF (study and all), "all" / left out = every material
        public string? SyllabusType { get; set; }
        public int PageNumber { get; set; } = 1;
        public int PageSize { get; set; } = 10;
    }
}
