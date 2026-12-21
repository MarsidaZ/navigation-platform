using System.Text.Json;
using Navigation.Contracts;

namespace Navigation.Messaging;

internal interface IEventConsumer
{
    static EventEnvelope<T> ReadEnvelope<T>(ReadOnlyMemory<byte> body)
    {
        var message = JsonSerializer.Deserialize<EventEnvelope<T>>(body.Span);
        if (message is null || message.Payload is null || message.Version != 1 ||
            message.Type != typeof(T).Name || message.EventId == Guid.Empty ||
            message.OccurredAt == default || string.IsNullOrWhiteSpace(message.CorrelationId))
        {
            throw new InvalidDataException("Invalid event envelope.");
        }

        return message;
    }

    Task HandleAsync(string eventType, ReadOnlyMemory<byte> body, CancellationToken cancellationToken);
}
