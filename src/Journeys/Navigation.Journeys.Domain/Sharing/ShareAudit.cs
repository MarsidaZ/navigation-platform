namespace Navigation.Journeys.Domain;

public sealed record ShareAudit(
    Guid Id,
    Guid JourneyId,
    Guid ActorId,
    Guid? RecipientUserId,
    string Action,
    DateTimeOffset Timestamp);
