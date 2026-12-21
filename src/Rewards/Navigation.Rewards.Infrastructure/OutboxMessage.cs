using System.Text.Json;
using Navigation.Contracts;

namespace Navigation.Rewards.Infrastructure;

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

    public static OutboxMessage From(EventEnvelope<DailyGoalAchieved> envelope) => new()
    {
        EventId = envelope.EventId,
        Type = envelope.Type,
        Payload = JsonSerializer.Serialize(envelope),
        CorrelationId = envelope.CorrelationId,
        OccurredAt = envelope.OccurredAt,
    };
}
