using Navigation.Journeys.Application;
using Navigation.Journeys.Domain;
using Xunit;

namespace Navigation.Journeys.UnitTests;

public sealed class JourneyTests
{
    private static readonly DateTimeOffset Now = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);

    [Theory]
    [InlineData("0")]
    [InlineData("-1")]
    [InlineData("10000000000")]
    [InlineData("0.001")]
    [InlineData("2.100")]
    public void RejectsInvalidDistance(string distance)
    {
        var km = decimal.Parse(distance, System.Globalization.CultureInfo.InvariantCulture);
        Assert.Throws<InvalidJourneyException>(() => Create(Now.AddMinutes(-10), Now, km));
    }

    [Fact]
    public void RejectsInvalidJourneyDetails()
    {
        Assert.Throws<InvalidJourneyException>(() => Create(Now, Now));
        Assert.Throws<InvalidJourneyException>(() => Create(Now, Now.AddHours(-1)));
        Assert.Throws<InvalidJourneyException>(() => Create(Now, Now.AddHours(1)));
        Assert.Throws<InvalidJourneyException>(() => Create(Now.AddHours(-1), Now, location: " "));
        Assert.Throws<InvalidJourneyException>(() => Create(Now.AddHours(-1), Now, type: (TransportationType)88));
    }

    [Fact]
    public void OwnerCanDeleteOnlyOnce()
    {
        var arrival = Now.AddMinutes(-5).ToOffset(TimeSpan.FromHours(2));
        var journey = Create(Now.AddDays(-2), arrival);
        Assert.Equal(new DateOnly(2025, 12, 31), journey.CalendarDate);
        Assert.Equal(TimeSpan.Zero, journey.ArrivalTime.Offset);
        Assert.False(journey.IsDailyGoalAchieved);
        Assert.False(journey.TryDelete(Guid.NewGuid(), Now));
        Assert.Null(journey.DeletedAt);
        Assert.True(journey.TryDelete(journey.UserId, Now));
        Assert.False(journey.TryDelete(journey.UserId, Now.AddMinutes(1)));
        Assert.Equal(Now, journey.DeletedAt);
    }

    [Fact]
    public void RewardRequiresMatchingUserAndDay()
    {
        var journey = Create(Now.AddHours(-1), Now);
        Assert.True(journey.TryDelete(journey.UserId, Now));
        Assert.Throws<InvalidDataException>(() => journey.MarkDailyGoal(Guid.NewGuid(), journey.CalendarDate));
        Assert.Throws<InvalidDataException>(() => journey.MarkDailyGoal(journey.UserId, journey.CalendarDate.AddDays(1)));
        Assert.False(journey.IsDailyGoalAchieved);
        journey.MarkDailyGoal(journey.UserId, journey.CalendarDate);
        journey.MarkDailyGoal(journey.UserId, journey.CalendarDate);
        Assert.True(journey.IsDailyGoalAchieved);
        Assert.NotNull(journey.DeletedAt);
    }

    [Fact]
    public void RejectsInvalidAdminQueries()
    {
        var search = new SearchJourneysValidator();
        Assert.True(search.Validate(new SearchJourneys()).IsValid);
        Assert.False(search.Validate(new SearchJourneys { Page = 0 }).IsValid);
        Assert.False(search.Validate(new SearchJourneys { PageSize = 101 }).IsValid);
        Assert.False(search.Validate(new SearchJourneys { Page = int.MaxValue }).IsValid);
        Assert.False(search.Validate(new SearchJourneys { Direction = "up" }).IsValid);
        Assert.False(search.Validate(new SearchJourneys { TransportationType = "0" }).IsValid);
        Assert.False(search.Validate(new SearchJourneys { OrderBy = "DeletedAt" }).IsValid);
        var monthly = new MonthlyStatisticsValidator();
        Assert.False(monthly.Validate(new MonthlyStatistics { Year = 2025, Month = 13 }).IsValid);
        Assert.False(monthly.Validate(new MonthlyStatistics { Year = 2025, Month = 1, OrderBy = "Id" }).IsValid);
    }

    private static Journey Create(
        DateTimeOffset start,
        DateTimeOffset end,
        decimal km = 2.12m,
        string location = "Tirana",
        TransportationType type = TransportationType.Walking) =>
        Journey.Create(Guid.NewGuid(), location, start, location, end, type, km, Now);
}
