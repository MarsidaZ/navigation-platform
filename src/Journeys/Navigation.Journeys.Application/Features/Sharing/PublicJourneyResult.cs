namespace Navigation.Journeys.Application;

// An existing link with no visible journey has been revoked.
public sealed record PublicJourneyResult(PublicJourneyDto? Journey);
