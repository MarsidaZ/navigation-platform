namespace Navigation.Identity.Domain;

public sealed record UserStatusAudit(
    Guid Id,
    Guid UserId,
    Guid ActorId,
    AccountStatus PreviousStatus,
    AccountStatus NewStatus,
    DateTimeOffset Timestamp)
{
    public bool RevokesSessions => this.NewStatus != AccountStatus.Active;

    public static UserStatusAudit? CreateIfChanged(
        Guid userId,
        Guid actorId,
        AccountStatus previousStatus,
        AccountStatus newStatus,
        DateTimeOffset timestamp) =>
        previousStatus == newStatus
            ? null
            : new(Guid.NewGuid(), userId, actorId, previousStatus, newStatus, timestamp);
}
