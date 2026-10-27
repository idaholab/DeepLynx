using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;

namespace deeplynx.models;

public class FileDeletedMessage
{
    [Required] [JsonPropertyName("record_id")] public long RecordId { get; set; }

    [Required] [JsonPropertyName("organization_id")] public long OrganizationId { get; set; }

    [Required] [JsonPropertyName("project_id")] public long ProjectId { get; set; }
}