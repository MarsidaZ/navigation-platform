using Navigation.Journeys.Domain;

namespace Navigation.Journeys.Application;

public sealed record PublicJourneyDto(
    string StartLocation,
    DateTimeOffset StartTime,
    string ArrivalLocation,
    DateTimeOffset ArrivalTime,
    TransportationType TransportationType,
    decimal DistanceKm);
