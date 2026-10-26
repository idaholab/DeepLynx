using System.Text.Json.Serialization;

namespace deeplynx.models;

public class RenameExtractionItemRequestDto
{
    [JsonPropertyName("new_name")] public string NewName { get; set; } = null!;
    [JsonPropertyName("confirm_merge")] public bool ConfirmMerge { get; set; }
}