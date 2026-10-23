using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;

namespace deeplynx.models;

/// <summary>
///     Base DTO carrying the resolved AI model configuration (VLM, LLM and embedding model) for an event.
///     Derive from this and add the event-specific details.
/// </summary>
public class AiModelConfigDto
{
    [Required]
    [JsonPropertyName("vlm_server_url")]
    public string VlmServerUrl { get; set; }

    [Required]
    [JsonPropertyName("vlm_model_name")]
    public string VlmName { get; set; }

    [JsonPropertyName("vlm_auth_token")]
    public string? VlmToken { get; set; }

    [JsonPropertyName("llm_server_url")]
    public string? LlmServerUrl { get; set; }

    [JsonPropertyName("llm_model_name")]
    public string? LlmName { get; set; }

    [JsonPropertyName("llm_auth_token")]
    public string? LlmToken { get; set; }

    [Required]
    [JsonPropertyName("embedding_server_url")]
    public string EmbeddingServerUrl { get; set; }

    [Required]
    [JsonPropertyName("embedding_model_name")]
    public string EmbeddingModelName { get; set; }

    [JsonPropertyName("embedding_auth_token")]
    public string? EmbeddingModelToken { get; set; }
}
