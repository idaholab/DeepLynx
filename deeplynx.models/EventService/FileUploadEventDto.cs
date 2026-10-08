namespace deeplynx.models;

public class FileUploadEvent : EventBase
{
    public long RecordId {get; set;}
    public long DataSourceId {get; set;}
    public long ObjectStorageId {get; set;}
    public long UploadedBy {get; set;}
    public string FileName {get; set;}
    public string FileType {get; set;}
    public long FileSize {get; set;}
    public string? Uri {get; set;}
    public bool EmbeddingRequested {get; set;}
}