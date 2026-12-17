using Navigation.Identity.Application;
using Navigation.Identity.Domain;
using Xunit;

namespace Navigation.Identity.UnitTests;

public sealed class AccountTests
{
    [Fact]
    public void SessionExpiresAtFifteenMinutesAndRevocationIsFinal()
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
    public void StatusTransitionRecordsActorAndRevocationPolicy(AccountStatus previous, AccountStatus next, bool revoke)
    {
        var id = Guid.NewGuid();
        var actor = Guid.NewGuid();
        var now = DateTimeOffset.UtcNow;
        var change = UserStatusAudit.ForChange(id, actor, previous, next, now);
        Assert.NotNull(change);
        Assert.Equal(revoke, change.RevokesSessions);
        Assert.Equal(actor, change.ActorId);
        Assert.Equal(id, change.UserId);
        Assert.Equal(previous, change.PreviousStatus);
        Assert.Equal(next, change.NewStatus);
        Assert.Null(UserStatusAudit.ForChange(id, actor, next, next, now));
    }

    [Fact]
    public void InvalidCredentialsFailBeforeAuthentication()
    {
        var validation = new CredentialsValidator().Validate(new Credentials { Email = "invalid", Password = string.Empty });
        Assert.Contains(validation.Errors, error => error.PropertyName == nameof(Credentials.Email));
        Assert.Contains(validation.Errors, error => error.PropertyName == nameof(Credentials.Password));
    }
}
