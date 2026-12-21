namespace Navigation.Identity.Domain;

public sealed class Session
{
    public Session(Guid userId, DateTimeOffset createdAt)
    {
        this.UserId = userId;
        this.CreatedAt = createdAt;
        this.ExpiresAt = createdAt.AddMinutes(15);
    }

    public Guid Id { get; private set; } = Guid.NewGuid();

    public Guid UserId { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset ExpiresAt { get; private set; }

    public DateTimeOffset? RevokedAt { get; private set; }

    public bool IsValidAt(DateTimeOffset now) => this.RevokedAt is null && this.CreatedAt <= now && now < this.ExpiresAt;

    public void Revoke(DateTimeOffset now) => this.RevokedAt ??= now;
}
