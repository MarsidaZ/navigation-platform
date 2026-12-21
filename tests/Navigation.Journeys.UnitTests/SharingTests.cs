using Navigation.Journeys.Domain;
using Xunit;

namespace Navigation.Journeys.UnitTests;

public sealed class SharingTests
{
    [Fact]
    public void ValidatesAndDeduplicatesRecipients()
    {
        var owner = Guid.NewGuid();
        var recipient = Guid.NewGuid();
        Assert.Throws<InvalidJourneyException>(() => JourneyShare.ValidateRecipients(owner, []));
        Assert.Throws<InvalidJourneyException>(() => JourneyShare.ValidateRecipients(owner, [Guid.Empty]));
        Assert.Throws<InvalidJourneyException>(() => JourneyShare.ValidateRecipients(owner, [recipient, owner]));
        Assert.Equal(recipient, Assert.Single(JourneyShare.ValidateRecipients(owner, [recipient, recipient])));
    }

    [Fact]
    public void RevocationKeepsFirstTimestamp()
    {
        var start = DateTimeOffset.UnixEpoch;
        var link = new PublicLink(Guid.NewGuid(), "hash", start);
        Assert.Null(link.RevokedAt);
        link.Revoke(start.AddMinutes(1));
        link.Revoke(start.AddMinutes(2));
        Assert.Equal(start.AddMinutes(1), link.RevokedAt);
    }
}
