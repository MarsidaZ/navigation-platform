namespace Navigation.Journeys.Domain;

public sealed class Journey
{
    private Journey()
    {
    }

    public Guid Id { get; private set; } = Guid.NewGuid();

    public Guid UserId { get; private set; }

    public string StartLocation { get; private set; } = string.Empty;

    public DateTimeOffset StartTime { get; private set; }

    public string ArrivalLocation { get; private set; } = string.Empty;

    public DateTimeOffset ArrivalTime { get; private set; }

    public TransportationType TransportationType { get; private set; }

    public decimal DistanceKm { get; private set; }

    public bool IsDailyGoalAchieved { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset? DeletedAt { get; private set; }

    public DateOnly CalendarDate => DateOnly.FromDateTime(this.ArrivalTime.UtcDateTime);

    public static Journey Create(
        Guid userId,
        string startLocation,
        DateTimeOffset startTime,
        string arrivalLocation,
        DateTimeOffset arrivalTime,
        TransportationType transportationType,
        decimal distanceKm,
        DateTimeOffset now)
    {
        if (userId == Guid.Empty || string.IsNullOrWhiteSpace(startLocation) || string.IsNullOrWhiteSpace(arrivalLocation))
        {
            throw new InvalidJourneyException("Owner and both locations are required.");
        }

        if (!Enum.IsDefined(transportationType))
        {
            throw new InvalidJourneyException("Unknown transportation type.");
        }

        if (distanceKm <= 0 || distanceKm > 9999999999.99m || distanceKm.Scale > 2)
        {
            throw new InvalidJourneyException("Distance must be positive and fit numeric(12,2) without rounding.");
        }

        var startUtc = NormalizeUtcTimestamp(startTime);
        var arrivalUtc = NormalizeUtcTimestamp(arrivalTime);
        if (startTime == default || arrivalUtc <= startUtc || arrivalTime > now)
        {
            throw new InvalidJourneyException("Arrival must follow departure and cannot be in the future.");
        }

        return new Journey
        {
            UserId = userId,
            StartLocation = startLocation.Trim(),
            StartTime = startUtc,
            ArrivalLocation = arrivalLocation.Trim(),
            ArrivalTime = arrivalUtc,
            TransportationType = transportationType,
            DistanceKm = distanceKm,
            CreatedAt = NormalizeUtcTimestamp(now),
        };
    }

    public void MarkDailyGoal(Guid userId, DateOnly calendarDate)
    {
        if (this.UserId != userId || this.CalendarDate != calendarDate)
        {
            throw new InvalidDataException("Reward does not match the journey.");
        }

        this.IsDailyGoalAchieved = true;
    }

    public bool TryDelete(Guid actorId, DateTimeOffset now)
    {
        if (actorId != this.UserId || this.DeletedAt.HasValue)
        {
            return false;
        }

        this.DeletedAt = NormalizeUtcTimestamp(now);
        return true;
    }

    // PostgreSQL timestamps have microsecond precision.
    private static DateTimeOffset NormalizeUtcTimestamp(DateTimeOffset value) =>
        new(value.UtcTicks - (value.UtcTicks % TimeSpan.TicksPerMicrosecond), TimeSpan.Zero);
}
