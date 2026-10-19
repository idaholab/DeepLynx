namespace deeplynx.models;

/// <summary>
/// Progress/completion update for an embedding job. OrganizationId and ProjectId are inherited from <see cref="EventBase"/>.
/// Routed by type name: RabbitMQ queue "EmbeddingUpdateEvent" / EventBridge detail-type "EmbeddingUpdateEvent".
/// </summary>
public class EmbeddingUpdateEvent : EventBase
{
    public long OrganizationId {get; set;}
    public long ProjectId {get; set;}
    public long RecordId {get; set;}
    public string JobId {get; set;} = string.Empty;
    public string Stage {get; set;} = string.Empty;
    public string Status {get; set;} = string.Empty;
    public float Progress {get; set;}
    public string? Error {get; set;}
}
