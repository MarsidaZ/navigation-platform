namespace Navigation.Journeys.Domain;

public sealed record JourneyShare(Guid JourneyId, Guid RecipientUserId, DateTimeOffset CreatedAt)
{
    public static Guid[] ValidateRecipients(Guid ownerId, Guid[] recipientIds)
    {
        if (recipientIds.Length == 0 || recipientIds.Contains(Guid.Empty) || recipientIds.Contains(ownerId))
        {
            throw new InvalidJourneyException("Provide at least one recipient and exclude the owner.");
        }

        return recipientIds.Distinct().ToArray();
    }
}
