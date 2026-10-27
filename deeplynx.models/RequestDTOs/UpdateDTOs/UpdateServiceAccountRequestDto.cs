namespace deeplynx.models;

public class UpdateServiceAccountRequestDto
{
    public string? Name { get; set; }
    public long? RoleId { get; set; }
    public bool? IsProjectAdmin { get; set; }
}