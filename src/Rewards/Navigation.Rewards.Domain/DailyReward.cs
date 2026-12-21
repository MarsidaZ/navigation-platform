namespace Navigation.Rewards.Domain;

public sealed record DailyReward(Guid UserId, DateOnly CalendarDate, Guid TriggerJourneyId, DateTimeOffset AwardedAt);
