using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;
using deeplynx.models;
namespace deeplynx.models;
public class InsightUploadRequestDto : AiModelConfigDto
{
    [Required]
    [JsonPropertyName("file_info")]
    public List<FileInfoDto> FileInfo { get; set; }

    [JsonPropertyName("overwrite")] public bool Overwrite { get; set; } = false;
    
    [JsonPropertyName("user_jwt")]
    public string? UserJwt { get; set; }

    public class FileInfoDto
    {
        [Required]
        [JsonPropertyName("fileId")]
        public long FileId { get; set; }

        [Required]
        [JsonPropertyName("fileURI")]
        public string FileUri { get; set; }
    }
}