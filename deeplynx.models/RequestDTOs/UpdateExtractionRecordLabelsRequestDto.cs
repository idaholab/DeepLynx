using System.Text.Json.Serialization;

namespace deeplynx.models;

public class UpdateExtractionRecordLabelsRequestDto
{
    [JsonPropertyName("label_ids")] public List<long> LabelIds { get; set; } = [];
}