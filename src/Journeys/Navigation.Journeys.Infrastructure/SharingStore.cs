using Microsoft.EntityFrameworkCore;
using Navigation.Journeys.Application;
using Navigation.Journeys.Domain;

namespace Navigation.Journeys.Infrastructure;

public sealed class SharingStore(JourneyDatabase database, TimeProvider clock) : ISharingStore
{
    public Task<bool> IsOwnerAsync(Guid userId, Guid journeyId, CancellationToken cancellationToken) =>
        database.Journeys.AnyAsync(journey => journey.Id == journeyId && journey.UserId == userId, cancellationToken);

    public Task<bool> ShareAsync(ShareJourney request, CancellationToken cancellationToken) =>
        this.UpdateSharingAsync(
            request.UserId,
            request.JourneyId,
            async (journey, now) =>
            {
                var existingRecipientIds = await database.JourneyShares
                    .Where(share => share.JourneyId == journey.Id && request.RecipientIds.Contains(share.RecipientUserId))
                    .Select(share => share.RecipientUserId)
                    .ToListAsync(cancellationToken);
                foreach (var recipientId in request.RecipientIds.Except(existingRecipientIds))
                {
                    database.JourneyShares.Add(new JourneyShare(journey.Id, recipientId, now));
                    RecordAudit(database, journey, "Shared", now, recipientId);
                }
            },
            cancellationToken);

    public Task<bool> UnshareAsync(UnshareJourney request, CancellationToken cancellationToken) =>
        this.UpdateSharingAsync(
            request.UserId,
            request.JourneyId,
            (journey, now) =>
                RemoveSharesAsync(database, journey, request.RecipientId, now, cancellationToken),
            cancellationToken);

    public async Task<IReadOnlyList<JourneyDto>> ListSharedAsync(Guid userId, CancellationToken cancellationToken) =>
        await database.Journeys.AsNoTracking()
            .Where(journey => database.JourneyShares.Any(share =>
                share.JourneyId == journey.Id && share.RecipientUserId == userId))
            .OrderByDescending(journey => journey.ArrivalTime)
            .ThenBy(journey => journey.Id)
            .Select(JourneyStore.ToJourneyDto)
            .ToListAsync(cancellationToken);

    public Task<bool> ReplaceLinkAsync(CreatePublicLink request, string tokenHash, CancellationToken cancellationToken) =>
        this.UpdateSharingAsync(
            request.UserId,
            request.JourneyId,
            async (journey, now) =>
            {
                await RevokeActiveLinkAsync(database, journey, now, cancellationToken);

                // Release the partial unique index entry before inserting the new link in this transaction.
                await database.SaveChangesAsync(cancellationToken);
                database.PublicLinks.Add(new PublicLink(journey.Id, tokenHash, now));
                RecordAudit(database, journey, "LinkCreated", now);
            },
            cancellationToken);

    public Task<bool> RevokeLinkAsync(RevokePublicLink request, CancellationToken cancellationToken) =>
        this.UpdateSharingAsync(
            request.UserId,
            request.JourneyId,
            (journey, now) =>
                RevokeActiveLinkAsync(database, journey, now, cancellationToken),
            cancellationToken);

    public Task<PublicJourneyResult?> FindPublicJourneyAsync(string tokenHash, CancellationToken cancellationToken)
    {
        // Include deleted journeys here only so a known token can return 410.
        var query =
            from link in database.PublicLinks.AsNoTracking()
            join journey in database.Journeys.IgnoreQueryFilters() on link.JourneyId equals journey.Id
            where link.TokenHash == tokenHash
            select new PublicJourneyResult(
                link.RevokedAt != null || journey.DeletedAt != null
                    ? null
                    : new PublicJourneyDto(
                        journey.StartLocation,
                        journey.StartTime,
                        journey.ArrivalLocation,
                        journey.ArrivalTime,
                        journey.TransportationType,
                        journey.DistanceKm));

        return query.SingleOrDefaultAsync(cancellationToken);
    }

    internal static async Task RevokeAllAccessAsync(
        JourneyDatabase database, Journey journey, DateTimeOffset now, CancellationToken cancellationToken)
    {
        await RemoveSharesAsync(database, journey, null, now, cancellationToken);
        await RevokeActiveLinkAsync(database, journey, now, cancellationToken);
    }

    private static async Task RemoveSharesAsync(
        JourneyDatabase database, Journey journey, Guid? recipientId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var shares = await database.JourneyShares.Where(share =>
            share.JourneyId == journey.Id && (recipientId == null || share.RecipientUserId == recipientId))
            .ToListAsync(cancellationToken);
        foreach (var share in shares)
        {
            database.JourneyShares.Remove(share);
            RecordAudit(database, journey, "Unshared", now, share.RecipientUserId);
        }
    }

    private static async Task RevokeActiveLinkAsync(
        JourneyDatabase database, Journey journey, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var activeLink = await database.PublicLinks.SingleOrDefaultAsync(
            link => link.JourneyId == journey.Id && link.RevokedAt == null, cancellationToken);
        if (activeLink is not null)
        {
            activeLink.Revoke(now);
            RecordAudit(database, journey, "LinkRevoked", now);
        }
    }

    private static void RecordAudit(
        JourneyDatabase database, Journey journey, string action, DateTimeOffset now, Guid? recipientId = null) =>
        database.ShareAudits.Add(new ShareAudit(Guid.NewGuid(), journey.Id, journey.UserId, recipientId, action, now));

    private async Task<bool> UpdateSharingAsync(
        Guid userId, Guid journeyId, Func<Journey, DateTimeOffset, Task> change, CancellationToken cancellationToken)
    {
        await using var transaction = await database.Database.BeginTransactionAsync(cancellationToken);
        var journey = await database.LockOwnedJourneyAsync(userId, journeyId, cancellationToken);
        if (journey is null)
        {
            return false;
        }

        await change(journey, clock.GetUtcNow());
        await database.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return true;
    }
}
