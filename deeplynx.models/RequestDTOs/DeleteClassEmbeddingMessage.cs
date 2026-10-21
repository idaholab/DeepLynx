using System.Text.Json.Serialization;

namespace deeplynx.models;

public class DeleteClassEmbeddingMessage
{
    [JsonPropertyName("class_id")] public long ClassId { get; set; }
    [JsonPropertyName("orgaization_id")] public long OrganizationId { get; set; }
    [JsonPropertyName("project_id")] public long? ProjectId { get; set; }
    [JsonPropertyName("user_id")] public long UserId { get; set; }
}