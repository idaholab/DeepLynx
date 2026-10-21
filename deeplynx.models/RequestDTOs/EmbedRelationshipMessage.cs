using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;

namespace deeplynx.models;

/// <summary>
///     Message emitted when a relationship is created or updated. Carries the default AI model
///     configuration so consumers (e.g. Insight) can embed the relationship.
/// </summary>
public class EmbedRelationshipMessage : AiModelConfigDto
{
    /// <summary>The operation that triggered the event: "create" or "update".</summary>
    [Required] [JsonPropertyName("operation")] public string Operation { get; set; } = null!;

    [JsonPropertyName("relationship_id")] public long RelationshipId { get; set; }

    [JsonPropertyName("organization_id")] public long OrganizationId { get; set; }

    [JsonPropertyName("project_id")] public long? ProjectId { get; set; }

    [JsonPropertyName("user_id")] public long UserId { get; set; }

    [Required] [JsonPropertyName("name")] public string Name { get; set; } = null!;

    [JsonPropertyName("description")] public string? Description { get; set; }

    [JsonPropertyName("properties")] public string? Properties { get; set; }

    [JsonPropertyName("uuid")] public string? Uuid { get; set; }

    [JsonPropertyName("origin_id")] public long? OriginId { get; set; }

    [JsonPropertyName("destination_id")] public long? DestinationId { get; set; }
}
