namespace Navigation.Identity.Infrastructure;

public sealed class OutboxMessage
{
    public Guid EventId { get; init; }

    public required string Type { get; init; }

    public required string Payload { get; init; }

    public required string CorrelationId { get; init; }

    public DateTimeOffset OccurredAt { get; init; }

    public DateTimeOffset? PublishedAt { get; set; }

    public int Attempts { get; set; }

    public DateTimeOffset? NextRetry { get; set; }
}
