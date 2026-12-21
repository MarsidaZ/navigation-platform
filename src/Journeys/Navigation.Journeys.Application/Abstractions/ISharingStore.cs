namespace Navigation.Journeys.Application;

public interface ISharingStore
{
    Task<bool> IsOwnerAsync(Guid userId, Guid journeyId, CancellationToken cancellationToken);

    Task<bool> ShareAsync(ShareJourney request, CancellationToken cancellationToken);

    Task<bool> UnshareAsync(UnshareJourney request, CancellationToken cancellationToken);

    Task<IReadOnlyList<JourneyDto>> ListSharedAsync(Guid userId, CancellationToken cancellationToken);

    Task<bool> ReplaceLinkAsync(CreatePublicLink request, string tokenHash, CancellationToken cancellationToken);

    Task<bool> RevokeLinkAsync(RevokePublicLink request, CancellationToken cancellationToken);

    Task<PublicJourneyResult?> FindPublicJourneyAsync(string tokenHash, CancellationToken cancellationToken);
}
