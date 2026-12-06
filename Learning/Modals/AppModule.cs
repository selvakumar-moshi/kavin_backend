using System.Text.Json.Serialization;
using MongoDB.Bson;
using MongoDB.Bson.Serialization.Attributes;

namespace LearningBackendAPI.Models
{
    // A module (section) of the mobile app, managed from the admin panel. Position controls the order the app shows them in;
    // Route is the screen the app opens for it.
    [BsonIgnoreExtraElements]
    public class AppModule
    {
        [BsonId]
        [BsonRepresentation(BsonType.ObjectId)]
        public string Id { get; set; } = null!;

        [BsonElement("moduleName")]
        public string ModuleName { get; set; } = null!;

        [BsonElement("moduleImage")]
        public string? ModuleImage { get; set; }

        // S3 key of the image, so it can be deleted when replaced or when the module is removed. Not returned.
        [BsonElement("moduleImageKey")]
        [JsonIgnore]
        public string? ModuleImageKey { get; set; }

        [BsonElement("description")]
        public string? Description { get; set; }

        [BsonElement("route")]
        public string Route { get; set; } = null!;

        // What the cards inside this module are (course, batch, quiz ...), i.e. which kind of id a notification's itemId is.
        // Null = the module has no cards to open.
        [BsonElement("itemType")]
        public string? ItemType { get; set; }

        [BsonElement("position")]
        public int Position { get; set; }

        [BsonElement("createdAt")]
        public DateTime CreatedAt { get; set; }

        [BsonElement("updatedAt")]
        public DateTime? UpdatedAt { get; set; }
    }
}
