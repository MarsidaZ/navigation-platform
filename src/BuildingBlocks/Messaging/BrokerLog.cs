using Microsoft.Extensions.Logging;

namespace Navigation.Messaging;

/// <summary>Broker diagnostics that omit payloads and connection details.</summary>
internal static partial class BrokerLog
{
    [LoggerMessage(100, LogLevel.Warning, "Messaging interrupted ({ErrorType}). Reconnecting.")]
    public static partial void Disconnected(ILogger logger, string errorType);

    [LoggerMessage(101, LogLevel.Warning, "Delivery on {Queue} failed ({ErrorType}), attempt {Attempt}, dead letter {Rejected} ({CorrelationId}).")]
    public static partial void DeliveryFailed(ILogger logger, string queue, int attempt, bool rejected, string errorType, string correlationId);

    [LoggerMessage(102, LogLevel.Information, "Broker connection ready.")]
    public static partial void Connected(ILogger logger);

    [LoggerMessage(103, LogLevel.Information, "Published {EventType} {MessageId} ({CorrelationId}).")]
    public static partial void Published(ILogger logger, string eventType, Guid messageId, string correlationId);

    [LoggerMessage(104, LogLevel.Information, "Acknowledged {MessageId} on {Queue} ({CorrelationId}).")]
    public static partial void Acknowledged(ILogger logger, Guid messageId, string queue, string correlationId);

    [LoggerMessage(105, LogLevel.Warning, "Publication of {MessageId} postponed until {NextRetry} ({CorrelationId}).")]
    public static partial void Postponed(ILogger logger, Guid messageId, DateTimeOffset nextRetry, string correlationId);
}
