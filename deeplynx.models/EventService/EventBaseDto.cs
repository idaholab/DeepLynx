namespace deeplynx.models;

public abstract class EventBase
{
    public Guid EventId {get; set;} = Guid.NewGuid();
    public DateTime OccurredAt {get; set;} = DateTime.SpecifyKind(DateTime.UtcNow, DateTimeKind.Unspecified);
    public int SchemaVersion {get; set;} = 1;
    public long? OrganizationId {get; set;}
    public long? ProjectId {get; set;}
}