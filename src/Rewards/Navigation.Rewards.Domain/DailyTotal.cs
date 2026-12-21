namespace Navigation.Rewards.Domain;

public sealed class DailyTotal(Guid userId, DateOnly calendarDate)
{
    private const decimal ThresholdKm = 20m;

    public Guid UserId { get; } = userId;

    public DateOnly CalendarDate { get; } = calendarDate;

    public decimal TotalDistanceKm { get; private set; }

    public DailyReward? Add(JourneyProjection journey, bool alreadyAwarded, DateTimeOffset now)
    {
        this.ValidateJourney(journey);
        if (journey.IsDeleted)
        {
            return null;
        }

        var previousDistanceKm = this.TotalDistanceKm;
        this.TotalDistanceKm += journey.DistanceKm;
        var crossedThreshold = previousDistanceKm <= ThresholdKm && this.TotalDistanceKm > ThresholdKm;
        return crossedThreshold && !alreadyAwarded
            ? new DailyReward(this.UserId, this.CalendarDate, journey.JourneyId, now)
            : null;
    }

    public void Remove(JourneyProjection journey)
    {
        this.ValidateJourney(journey);
        if (!journey.IsDeleted)
        {
            this.TotalDistanceKm -= journey.DistanceKm;
            journey.Delete();
        }
    }

    private void ValidateJourney(JourneyProjection journey)
    {
        if (journey.UserId != this.UserId || journey.CalendarDate != this.CalendarDate || journey.DistanceKm <= 0)
        {
            throw new InvalidDataException("Journey does not belong to this user and day or has invalid distance.");
        }
    }
}
