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

    public static UserStatusAudit? ForChange(
        Guid userId,
        Guid actorId,
        AccountStatus previous,
        AccountStatus next,
        DateTimeOffset timestamp) =>
        previous == next ? null : new(Guid.NewGuid(), userId, actorId, previous, next, timestamp);
}
