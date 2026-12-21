using Microsoft.EntityFrameworkCore;
using Navigation.Contracts;
using Navigation.Messaging;

namespace Navigation.Journeys.Infrastructure;

internal sealed class GoalConsumer(JourneyDatabase database) : IEventConsumer
{
    public async Task HandleAsync(string eventType, ReadOnlyMemory<byte> body, CancellationToken cancellationToken)
    {
        if (eventType != nameof(DailyGoalAchieved))
        {
            throw new InvalidDataException("Unsupported goal event.");
        }

        var message = IEventConsumer.ReadEnvelope<DailyGoalAchieved>(body);
        var goal = message.Payload;
        await using var transaction = await database.Database.BeginTransactionAsync(cancellationToken);
        if (await ProcessedEvent.TryClaimAsync(database, "journeys", message.EventId, cancellationToken))
        {
            // A confirmed reward is historical, even if deletion won the race.
            var journey = await database.Journeys.IgnoreQueryFilters()
                .SingleOrDefaultAsync(item => item.Id == goal.TriggerJourneyId, cancellationToken)
                ?? throw new InvalidDataException("No journey for this reward.");
            journey.MarkDailyGoal(goal.UserId, goal.CalendarDate);
            await database.SaveChangesAsync(cancellationToken);
        }

        await transaction.CommitAsync(cancellationToken);
    }
}
