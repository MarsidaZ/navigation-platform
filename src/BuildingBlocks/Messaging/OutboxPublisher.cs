using System.Text;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using RabbitMQ.Client;

namespace Navigation.Messaging;

internal static class OutboxPublisher
{
    public static async Task<bool> TryPublishNextAsync(
        DbContext database, IChannel channel, ILogger logger, CancellationToken cancellationToken)
    {
        await using var transaction = await database.Database.BeginTransactionAsync(cancellationToken);
        var messages = await database.Database.SqlQuery<PendingMessage>($"""
            SELECT "EventId", "Type", "CorrelationId", "Payload"::text AS "Body", "Attempts"
            FROM "OutboxMessages"
            WHERE "PublishedAt" IS NULL AND ("NextRetry" IS NULL OR "NextRetry" <= now())
            ORDER BY "OccurredAt", "EventId"
            LIMIT 1 FOR UPDATE SKIP LOCKED
            """).ToListAsync(cancellationToken);
        if (messages.Count == 0)
        {
            await transaction.CommitAsync(cancellationToken);
            return false;
        }

        var message = messages[0];
        var properties = new BasicProperties
        {
            Persistent = true,
            MessageId = message.EventId.ToString(),
            ContentType = "application/json",
            Type = message.Type,
            CorrelationId = message.CorrelationId,
        };

        // The channel tracks publisher confirms and mandatory returns. Hold just one row during the wait.
        using var publishTimeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        publishTimeout.CancelAfter(TimeSpan.FromSeconds(5));
        try
        {
            await channel.BasicPublishAsync(
                BrokerTopology.Exchange,
                message.Type,
                mandatory: true,
                properties,
                Encoding.UTF8.GetBytes(message.Body),
                publishTimeout.Token);
        }
        catch (Exception) when (!cancellationToken.IsCancellationRequested)
        {
            var retryAt = DateTimeOffset.UtcNow.AddSeconds(Math.Min(60, 1 << Math.Min(6, message.Attempts)));
            await database.Database.ExecuteSqlAsync(
                $"""
                UPDATE "OutboxMessages" SET "Attempts" = "Attempts" + 1, "NextRetry" = {retryAt}
                WHERE "EventId" = {message.EventId}
                """,
                cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            BrokerLog.Postponed(logger, message.EventId, retryAt, message.CorrelationId);
            throw;
        }

        await database.Database.ExecuteSqlAsync(
            $"""
            UPDATE "OutboxMessages" SET "PublishedAt" = clock_timestamp(), "NextRetry" = NULL
            WHERE "EventId" = {message.EventId}
            """,
            cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        BrokerLog.Published(logger, message.Type, message.EventId, message.CorrelationId);
        return true;
    }

    private sealed record PendingMessage(Guid EventId, string Type, string CorrelationId, string Body, int Attempts);
}
