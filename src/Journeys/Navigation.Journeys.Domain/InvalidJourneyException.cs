namespace Navigation.Journeys.Domain;

public sealed class InvalidJourneyException(string message) : Exception(message);
