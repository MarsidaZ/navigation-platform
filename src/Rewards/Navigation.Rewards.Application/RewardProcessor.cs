using Navigation.Contracts;
using Navigation.Rewards.Domain;

namespace Navigation.Rewards.Application;

public static class RewardProcessor
{
    public static EventEnvelope<DailyGoalAchieved> CreateGoalEvent(DailyReward reward, string correlationId)
    {
        var goal = new DailyGoalAchieved(reward.UserId, reward.CalendarDate, reward.TriggerJourneyId);
        return new EventEnvelope<DailyGoalAchieved>(
            Guid.NewGuid(), nameof(DailyGoalAchieved), 1, reward.AwardedAt, correlationId, goal);
    }

    public static DailyReward? ApplyJourneyChange(
        DailyTotal total,
        JourneyProjection? existing,
        JourneyProjection incoming,
        bool alreadyAwarded,
        DateTimeOffset now)
    {
        if (existing is null)
        {
            // A first delivery can be a deletion. Keep its projection as a tombstone.
            return total.Add(incoming, alreadyAwarded, now);
        }

        if (existing.UserId != incoming.UserId || existing.CalendarDate != incoming.CalendarDate ||
            existing.DistanceKm != incoming.DistanceKm || existing.JourneyId != incoming.JourneyId)
        {
            throw new InvalidDataException("Journey events disagree.");
        }

        if (incoming.IsDeleted)
        {
            total.Remove(existing);
        }

        return null;
    }
}
