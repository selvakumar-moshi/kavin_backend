namespace LearningBackendAPI.DTOs
{
    public class BulkDeleteRequest
    {
        // Ids to delete, up to 100 per call. Duplicates are ignored.
        public List<string>? Ids { get; set; }
    }

    public class BulkDeleteFailure
    {
        public string Id { get; set; } = null!;
        public string Reason { get; set; } = null!;
    }

    // Not all-or-nothing: each id is deleted on its own, so some can succeed while others fail.
    public class BulkDeleteResult
    {
        public List<string> Deleted { get; set; } = new();
        public List<BulkDeleteFailure> Failed { get; set; } = new();
    }
}
