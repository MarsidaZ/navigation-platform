using Navigation.Journeys.Domain;

namespace Navigation.Journeys.Application;

public sealed record JourneyDto(
    Guid Id,
    Guid UserId,
    string StartLocation,
    DateTimeOffset StartTime,
    string ArrivalLocation,
    DateTimeOffset ArrivalTime,
    TransportationType TransportationType,
    decimal DistanceKm,
    bool IsDailyGoalAchieved,
    DateTimeOffset CreatedAt)
{
    public static JourneyDto From(Journey journey) => new(
        journey.Id,
        journey.UserId,
        journey.StartLocation,
        journey.StartTime,
        journey.ArrivalLocation,
        journey.ArrivalTime,
        journey.TransportationType,
        journey.DistanceKm,
        journey.IsDailyGoalAchieved,
        journey.CreatedAt);
}
