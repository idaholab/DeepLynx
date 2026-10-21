using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;

namespace deeplynx.models;

/// <summary>
///     Message emitted when a class is created or updated. Carries the default AI model
///     configuration so consumers (e.g. Insight) can embed the class.
/// </summary>
public class EmbedClassMessage : AiModelConfigDto
{
    /// <summary>The operation that triggered the event: "create" or "update".</summary>
    [Required] [JsonPropertyName("operation")] public string Operation { get; set; } = null!;

    [JsonPropertyName("class_id")] public long ClassId { get; set; }

    [JsonPropertyName("organization_id")] public long OrganizationId { get; set; }

    [JsonPropertyName("project_id")] public long? ProjectId { get; set; }

    [JsonPropertyName("user_id")] public long UserId { get; set; }

    [Required] [JsonPropertyName("name")] public string Name { get; set; } = null!;

    [JsonPropertyName("description")] public string? Description { get; set; }

    [JsonPropertyName("properties")] public string? Properties { get; set; }

    [JsonPropertyName("uuid")] public string? Uuid { get; set; }
}
