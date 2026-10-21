using System.Text.Json.Serialization;

namespace deeplynx.models;

/// <summary>
///     Message emitted when a relationship is deleted so consumers (e.g. Insight) can remove its embedding.
///     Intentionally carries no AI model configuration; a delete must not depend on model config or tokens.
/// </summary>
public class DeleteRelationshipEmbeddingMessage
{
    [JsonPropertyName("relationship_id")] public long RelationshipId { get; set; }

    [JsonPropertyName("organization_id")] public long OrganizationId { get; set; }

    [JsonPropertyName("project_id")] public long? ProjectId { get; set; }

    [JsonPropertyName("user_id")] public long UserId { get; set; }
}
