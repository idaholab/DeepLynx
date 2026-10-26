using System.Text.Json.Serialization;

namespace deeplynx.models;

public class UpdateExtractionItemPropertiesRequestDto
{
    [JsonPropertyName("properties")] public string? Properties { get; set; }
}