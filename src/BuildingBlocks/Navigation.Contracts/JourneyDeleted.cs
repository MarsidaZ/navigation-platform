namespace Navigation.Contracts;

public sealed record JourneyDeleted(Guid JourneyId, Guid UserId, DateOnly CalendarDate, decimal DistanceKm);
