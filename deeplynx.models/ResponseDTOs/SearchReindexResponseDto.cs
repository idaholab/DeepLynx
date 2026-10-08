using System.Text.Json.Serialization;

namespace deeplynx.models;

public class SearchReindexResponseDto
{
    [JsonPropertyName("started")]
    public bool Started { get; set; }

    [JsonPropertyName("message")]
    public string Message { get; set; } = null!;
}
