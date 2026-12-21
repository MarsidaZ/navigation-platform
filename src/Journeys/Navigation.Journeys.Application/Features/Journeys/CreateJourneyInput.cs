namespace Navigation.Journeys.Application;

public sealed record CreateJourneyInput(
    string StartLocation,
    DateTimeOffset StartTime,
    string ArrivalLocation,
    DateTimeOffset ArrivalTime,
    string TransportationType,
    decimal DistanceKm);
