using Navigation.Contracts;
using Navigation.Rewards.Domain;

namespace Navigation.Rewards.Application;

public sealed record JourneyChange(Guid EventId, string CorrelationId, JourneyProjection Journey)
{
    public static JourneyChange From(EventEnvelope<JourneyCreated> message)
    {
        var payload = message.Payload;
        var journey = CreateProjection(
            payload.JourneyId, payload.UserId, payload.CalendarDate, payload.DistanceKm, isDeleted: false);
        return new JourneyChange(message.EventId, message.CorrelationId, journey);
    }

    public static JourneyChange From(EventEnvelope<JourneyDeleted> message)
    {
        var payload = message.Payload;
        var journey = CreateProjection(
            payload.JourneyId, payload.UserId, payload.CalendarDate, payload.DistanceKm, isDeleted: true);
        return new JourneyChange(message.EventId, message.CorrelationId, journey);
    }

    private static JourneyProjection CreateProjection(
        Guid journeyId,
        Guid userId,
        DateOnly calendarDate,
        decimal distanceKm,
        bool isDeleted)
    {
        if (userId == Guid.Empty || journeyId == Guid.Empty || calendarDate == default ||
            distanceKm <= 0 || distanceKm > 9999999999.99m || distanceKm.Scale > 2)
        {
            throw new InvalidDataException("Invalid journey event.");
        }

        return new JourneyProjection(journeyId, userId, calendarDate, distanceKm, isDeleted);
    }
}
