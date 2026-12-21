namespace Navigation.Contracts;

public sealed record JourneyCreated(Guid JourneyId, Guid UserId, DateOnly CalendarDate, decimal DistanceKm);
