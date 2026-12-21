using System.Buffers.Text;
using System.Security.Cryptography;
using MediatR;
using Navigation.Journeys.Domain;

namespace Navigation.Journeys.Application;

public sealed class SharingHandlers(ISharingStore store, IRecipientValidator recipientValidator) :
    IRequestHandler<ShareJourney, bool>,
    IRequestHandler<UnshareJourney, bool>,
    IRequestHandler<ListSharedJourneys, IReadOnlyList<JourneyDto>>,
    IRequestHandler<CreatePublicLink, string?>,
    IRequestHandler<RevokePublicLink, bool>,
    IRequestHandler<GetPublicJourney, PublicJourneyResult?>
{
    public async Task<bool> Handle(ShareJourney request, CancellationToken cancellationToken)
    {
        if (!await store.IsOwnerAsync(request.UserId, request.JourneyId, cancellationToken))
        {
            return false;
        }

        var recipientIds = JourneyShare.ValidateRecipients(request.UserId, request.RecipientIds);
        var allRecipientsActive = await recipientValidator.AreAllUsersActiveAsync(recipientIds, cancellationToken)
            ?? throw new IdentityUnavailableException();
        if (!allRecipientsActive)
        {
            throw new InvalidJourneyException("All recipients must be active users.");
        }

        return await store.ShareAsync(request with { RecipientIds = recipientIds }, cancellationToken);
    }

    public Task<bool> Handle(UnshareJourney request, CancellationToken cancellationToken) =>
        store.UnshareAsync(request, cancellationToken);

    public Task<IReadOnlyList<JourneyDto>> Handle(ListSharedJourneys request, CancellationToken cancellationToken) =>
        store.ListSharedAsync(request.UserId, cancellationToken);

    public async Task<string?> Handle(CreatePublicLink request, CancellationToken cancellationToken)
    {
        var token = Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(32));
        var tokenHash = PublicLink.HashToken(token);
        return await store.ReplaceLinkAsync(request, tokenHash, cancellationToken) ? token : null;
    }

    public Task<bool> Handle(RevokePublicLink request, CancellationToken cancellationToken) =>
        store.RevokeLinkAsync(request, cancellationToken);

    public Task<PublicJourneyResult?> Handle(GetPublicJourney request, CancellationToken cancellationToken) =>
        store.FindPublicJourneyAsync(request.TokenHash, cancellationToken);
}
