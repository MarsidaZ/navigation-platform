using Microsoft.EntityFrameworkCore;
using Navigation.Contracts;
using Navigation.Messaging;
using Navigation.Rewards.Application;
using Navigation.Rewards.Domain;

namespace Navigation.Rewards.Infrastructure;

internal sealed class JourneyConsumer(RewardDatabase database, TimeProvider clock) : IEventConsumer
{
    public async Task HandleAsync(string eventType, ReadOnlyMemory<byte> body, CancellationToken cancellationToken)
    {
        var change = eventType switch
        {
            nameof(JourneyCreated) => JourneyChange.From(IEventConsumer.ReadEnvelope<JourneyCreated>(body)),
            nameof(JourneyDeleted) => JourneyChange.From(IEventConsumer.ReadEnvelope<JourneyDeleted>(body)),
            _ => throw new InvalidDataException("Unsupported journey event."),
        };

        await using var transaction = await database.Database.BeginTransactionAsync(cancellationToken);
        if (!await ProcessedEvent.TryClaimAsync(database, "rewards", change.EventId, cancellationToken))
        {
            await transaction.CommitAsync(cancellationToken);
            return;
        }

        // Both event types lock the same user/day before inspecting the projection or reward.
        var incoming = change.Journey;
        var total = await this.LockDailyTotalAsync(incoming.UserId, incoming.CalendarDate, cancellationToken);
        var existing = await database.JourneyProjections.FindAsync([incoming.JourneyId], cancellationToken);
        var alreadyAwarded = await database.DailyRewards.AnyAsync(
            reward => reward.UserId == incoming.UserId && reward.CalendarDate == incoming.CalendarDate, cancellationToken);
        var newReward = RewardProcessor.ApplyJourneyChange(total, existing, incoming, alreadyAwarded, clock.GetUtcNow());
        if (existing is null)
        {
            database.JourneyProjections.Add(incoming);
        }

        if (newReward is not null)
        {
            database.DailyRewards.Add(newReward);
            var goalEvent = RewardProcessor.CreateGoalEvent(newReward, change.CorrelationId);
            database.OutboxMessages.Add(OutboxMessage.From(goalEvent));
        }

        await database.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    private async Task<DailyTotal> LockDailyTotalAsync(
        Guid userId, DateOnly calendarDate, CancellationToken cancellationToken)
    {
        await database.Database.ExecuteSqlAsync(
            $"""
            INSERT INTO "DailyTotals" ("UserId", "CalendarDate", "TotalDistanceKm")
            VALUES ({userId}, {calendarDate}, 0) ON CONFLICT DO NOTHING
            """,
            cancellationToken);

        return await database.DailyTotals.FromSql($"""
            SELECT * FROM "DailyTotals"
            WHERE "UserId" = {userId} AND "CalendarDate" = {calendarDate}
            FOR UPDATE
            """).SingleAsync(cancellationToken);
    }
}
