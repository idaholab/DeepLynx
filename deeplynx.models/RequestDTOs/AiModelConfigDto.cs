using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;

namespace deeplynx.models;

/// <summary>
///     Base DTO carrying the resolved AI model configuration (VLM and embedding model) for an event.
///     Derive from this and add the event-specific details.
/// </summary>
public class AiModelConfigDto
{
    [Required]
    [JsonPropertyName("llm_server_url")]
    public string VlmServerUrl { get; set; }

    [Required]
    [JsonPropertyName("llm_model_name")]
    public string VlmName { get; set; }

    [Required]
    [JsonPropertyName("embedding_server_url")]
    public string EmbeddingServerUrl { get; set; }

    [Required]
    [JsonPropertyName("embedding_model_name")]
    public string EmbeddingModelName { get; set; }

    [JsonPropertyName("llm_auth_token")]
    public string? VlmToken { get; set; }

    [JsonPropertyName("embedding_auth_token")]
    public string? EmbeddingModelToken { get; set; }
}
