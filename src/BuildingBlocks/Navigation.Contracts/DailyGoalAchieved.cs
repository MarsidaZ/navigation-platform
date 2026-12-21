namespace Navigation.Contracts;

public sealed record DailyGoalAchieved(Guid UserId, DateOnly CalendarDate, Guid TriggerJourneyId);
