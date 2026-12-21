namespace Navigation.Rewards.Domain;

public sealed class JourneyProjection(Guid journeyId, Guid userId, DateOnly calendarDate, decimal distanceKm, bool isDeleted)
{
    public Guid JourneyId { get; } = journeyId;

    public Guid UserId { get; } = userId;

    public DateOnly CalendarDate { get; } = calendarDate;

    public decimal DistanceKm { get; } = distanceKm;

    public bool IsDeleted { get; private set; } = isDeleted;

    internal void Delete() => this.IsDeleted = true;
}
