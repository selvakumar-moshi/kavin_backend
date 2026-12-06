namespace LearningBackendAPI.DTOs
{
    // multipart/form-data: the image is sent as the file "moduleImage"
    public class ModuleCreateRequest
    {
        public string? ModuleName { get; set; }
        public string? Description { get; set; }
        // The screen the app opens for this module, e.g. "/srbdrb". Unique across modules.
        public string? Route { get; set; }
        // Display order, lowest first. Left out = placed after the last module.
        public int? Position { get; set; }
        // What the cards in this module are: course, batch, quiz, studyMaterial, videoMaterial, questionPaper, liveClass or
        // syllabusMaterial. Left out = the module has no cards to open.
        public string? ItemType { get; set; }
        // JPG, PNG or WEBP
        public IFormFile? ModuleImage { get; set; }
    }

    // A field that is left out keeps its current value. Send Description as an empty string to clear it.
    public class ModuleUpdateRequest
    {
        public string? ModuleName { get; set; }
        public string? Description { get; set; }
        public string? Route { get; set; }
        public int? Position { get; set; }
        // See create. Send "" to clear it.
        public string? ItemType { get; set; }
        // Sending a file replaces the image
        public IFormFile? ModuleImage { get; set; }
    }
}
