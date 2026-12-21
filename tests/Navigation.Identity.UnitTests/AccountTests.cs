using Navigation.Identity.Application;
using Navigation.Identity.Domain;
using Xunit;

namespace Navigation.Identity.UnitTests;

public sealed class AccountTests
{
    [Fact]
    public void SessionExpiryAndRevocation()
    {
        var now = DateTimeOffset.UtcNow;
        var session = new Session(Guid.NewGuid(), now);
        Assert.False(session.IsValidAt(now.AddSeconds(-1)));
        Assert.True(session.IsValidAt(now));
        Assert.True(session.IsValidAt(now.AddMinutes(15).AddTicks(-1)));
        Assert.False(session.IsValidAt(now.AddMinutes(15)));

        session.Revoke(now.AddMinutes(1));
        session.Revoke(now.AddMinutes(2));
        Assert.Equal(now.AddMinutes(1), session.RevokedAt);
        Assert.False(session.IsValidAt(now.AddMinutes(3)));
    }

    [Theory]
    [InlineData(AccountStatus.Active, AccountStatus.Suspended, true)]
    [InlineData(AccountStatus.Active, AccountStatus.Deactivated, true)]
    [InlineData(AccountStatus.Deactivated, AccountStatus.Active, false)]
    public void StatusChangeSetsRevocationPolicy(
        AccountStatus previousStatus,
        AccountStatus newStatus,
        bool shouldRevokeSessions)
    {
        var userId = Guid.NewGuid();
        var actorId = Guid.NewGuid();
        var now = DateTimeOffset.UtcNow;
        var audit = UserStatusAudit.CreateIfChanged(userId, actorId, previousStatus, newStatus, now);
        Assert.NotNull(audit);
        Assert.Equal(shouldRevokeSessions, audit.RevokesSessions);
        Assert.Equal(actorId, audit.ActorId);
        Assert.Equal(userId, audit.UserId);
        Assert.Equal(previousStatus, audit.PreviousStatus);
        Assert.Equal(newStatus, audit.NewStatus);
        Assert.Null(UserStatusAudit.CreateIfChanged(userId, actorId, newStatus, newStatus, now));
    }

    [Fact]
    public void RejectsInvalidCredentials()
    {
        var validation = new CredentialsValidator().Validate(new Credentials { Email = "invalid", Password = string.Empty });
        Assert.Contains(validation.Errors, error => error.PropertyName == nameof(Credentials.Email));
        Assert.Contains(validation.Errors, error => error.PropertyName == nameof(Credentials.Password));
    }
}
