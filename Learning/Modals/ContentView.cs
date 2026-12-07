using MongoDB.Bson;
using MongoDB.Bson.Serialization.Attributes;

namespace LearningBackendAPI.Models
{
    // One student has opened one piece of content (study material, video, question paper, syllabus material or quiz).
    // Its existence is what removes the "(New)" badge for that student only; other students are unaffected.
    [BsonIgnoreExtraElements]
    public class ContentView
    {
        [BsonId]
        [BsonRepresentation(BsonType.ObjectId)]
        public string Id { get; set; } = null!;

        [BsonElement("userId")]
        public string UserId { get; set; } = null!;

        // One of Constants.ContentTypes
        [BsonElement("contentType")]
        public string ContentType { get; set; } = null!;

        [BsonElement("contentId")]
        public string ContentId { get; set; } = null!;

        // When the student first opened it; opening it again doesn't change it
        [BsonElement("viewedAt")]
        public DateTime ViewedAt { get; set; }
    }
}
