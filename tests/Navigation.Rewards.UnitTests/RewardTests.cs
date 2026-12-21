using Navigation.Contracts;
using Navigation.Rewards.Application;
using Navigation.Rewards.Domain;
using Xunit;

namespace Navigation.Rewards.UnitTests;

public sealed class RewardTests
{
    private static readonly DateTimeOffset Now = new(2026, 1, 2, 10, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly Day = new(2026, 1, 1);

    [Theory]
    [InlineData(1999, false)]
    [InlineData(2000, false)]
    [InlineData(2001, true)]
    public void RewardRequiresOver20Km(int distanceHundredths, bool expectReward)
    {
        var total = new DailyTotal(Guid.NewGuid(), Day);
        var journey = CreateJourney(total, distanceHundredths / 100m);
        var reward = RewardProcessor.ApplyJourneyChange(total, null, journey, alreadyAwarded: false, Now);
        Assert.Equal(expectReward, reward is not null);
        if (reward is not null)
        {
            Assert.Equal(journey.JourneyId, reward.TriggerJourneyId);
            Assert.Equal(Day, reward.CalendarDate);
            Assert.Equal(Now, reward.AwardedAt);
            var message = RewardProcessor.CreateGoalEvent(reward, "trace");
            Assert.Equal("trace", message.CorrelationId);
            Assert.Equal(nameof(DailyGoalAchieved), message.Type);
            Assert.Equal(total.UserId, message.Payload.UserId);
        }
    }

    [Fact]
    public void NoSecondRewardAfterDeletion()
    {
        var total = new DailyTotal(Guid.NewGuid(), Day);
        var first = CreateJourney(total, 18m);
        var second = CreateJourney(total, 3m);
        Assert.Null(RewardProcessor.ApplyJourneyChange(total, null, first, alreadyAwarded: false, Now));
        Assert.NotNull(RewardProcessor.ApplyJourneyChange(total, null, second, alreadyAwarded: false, Now));
        Assert.Null(RewardProcessor.ApplyJourneyChange(total, second, second, alreadyAwarded: true, Now));
        var deletion = new JourneyProjection(second.JourneyId, second.UserId, Day, 3m, true);
        Assert.Null(RewardProcessor.ApplyJourneyChange(total, second, deletion, alreadyAwarded: true, Now));
        Assert.Null(RewardProcessor.ApplyJourneyChange(total, second, deletion, alreadyAwarded: true, Now));
        Assert.Equal(18m, total.TotalDistanceKm);
        Assert.Null(RewardProcessor.ApplyJourneyChange(total, null, CreateJourney(total, 5m), alreadyAwarded: true, Now));
        Assert.Equal(23m, total.TotalDistanceKm);
    }

    [Fact]
    public void IgnoresLateCreateAfterDelete()
    {
        var total = new DailyTotal(Guid.NewGuid(), Day);
        var journey = CreateJourney(total, 25m);
        var deleted = new JourneyProjection(journey.JourneyId, journey.UserId, Day, 25m, true);
        Assert.Null(RewardProcessor.ApplyJourneyChange(total, null, deleted, alreadyAwarded: false, Now));
        Assert.Null(RewardProcessor.ApplyJourneyChange(total, deleted, journey, alreadyAwarded: false, Now));
        Assert.Equal(0m, total.TotalDistanceKm);
    }

    [Fact]
    public void IsolatesRewardsByUserAndDay()
    {
        var userId = Guid.NewGuid();
        var today = new DailyTotal(userId, Day);
        var tomorrow = new DailyTotal(userId, Day.AddDays(1));
        var otherUserTotal = new DailyTotal(Guid.NewGuid(), Day);
        foreach (var day in new[] { today, tomorrow, otherUserTotal })
        {
            var journey = CreateJourney(day, 21m);
            Assert.NotNull(RewardProcessor.ApplyJourneyChange(day, null, journey, alreadyAwarded: false, Now));
        }

        Assert.Throws<InvalidDataException>(() => today.Add(CreateJourney(otherUserTotal, 1m), alreadyAwarded: true, Now));
        Assert.Throws<InvalidDataException>(() => today.Add(CreateJourney(tomorrow, 1m), alreadyAwarded: true, Now));
    }

    private static JourneyProjection CreateJourney(DailyTotal day, decimal distanceKm) =>
        new(Guid.NewGuid(), day.UserId, day.CalendarDate, distanceKm, false);
}
