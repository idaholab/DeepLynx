namespace deeplynx.models;

/// <summary>
/// Published by Insight when a record's embedding has finished. OrganizationId and ProjectId are inherited from <see cref="EventBase"/>.
/// Routed by type name: RabbitMQ queue "EmbeddingCompletedEvent" / EventBridge detail-type "EmbeddingCompletedEvent".
/// </summary>
public class EmbeddingCompletedEvent : EventBase
{
    public long RecordId {get; set;}
    public string JobId {get; set;} = string.Empty;
}
