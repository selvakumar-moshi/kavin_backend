using MongoDB.Bson;
using MongoDB.Bson.Serialization.Attributes;

namespace LearningBackendAPI.Models
{
    [BsonIgnoreExtraElements]
    public class Course
    {
        [BsonId]
        [BsonRepresentation(BsonType.ObjectId)]
        public string Id { get; set; } = null!;

        [BsonElement("courseName")]
        public string CourseName { get; set; } = null!;

        [BsonElement("courseDescription")]
        public string CourseDescription { get; set; } = null!;

        [BsonElement("courseAmount")]
        public decimal CourseAmount { get; set; }

        // A course priced at 0 is a free course. Derived from the amount, so it can never disagree with it
        // (set the amount to 0 and the course is free; set it back above 0 and it is paid again)
        [BsonIgnore]
        public bool IsFree => CourseAmount == 0;

        // Optional course image for the mobile app (uploaded to S3); ImageKey is only for replacing / deleting it
        [BsonElement("imageUrl")]
        public string? ImageUrl { get; set; }

        [BsonElement("imageKey")]
        [System.Text.Json.Serialization.JsonIgnore]
        public string? ImageKey { get; set; }

        // "Free" or "Paid", shown in the course list
        [BsonIgnore]
        public string CourseType => IsFree ? Utils.Constants.CourseTypes.Free : Utils.Constants.CourseTypes.Paid;

        // Only filled in the response of create / update (not stored): whether sendPush was true, and how the push went - None (not
        // sent), Sent, PartiallyFailed or Failed with pushMessage saying why
        [BsonIgnore]
        [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
        public bool? SendPush { get; set; }

        [BsonIgnore]
        [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
        public string? PushStatus { get; set; }

        [BsonIgnore]
        [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
        public string? PushMessage { get; set; }

        [BsonElement("createdAt")]
        public DateTime CreatedAt { get; set; }

        [BsonElement("updatedAt")]
        public DateTime? UpdatedAt { get; set; }
    }
}