namespace Navigation.Contracts;

public sealed record EventEnvelope<T>(
    Guid EventId,
    string Type,
    int Version,
    DateTimeOffset OccurredAt,
    string CorrelationId,
    T Payload);
