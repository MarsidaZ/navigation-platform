using Microsoft.EntityFrameworkCore;
using Navigation.Messaging;
using Navigation.Rewards.Domain;

namespace Navigation.Rewards.Infrastructure;

public sealed class RewardDatabase(DbContextOptions<RewardDatabase> options) : DbContext(options)
{
    public DbSet<DailyTotal> DailyTotals => this.Set<DailyTotal>();

    public DbSet<DailyReward> DailyRewards => this.Set<DailyReward>();

    public DbSet<JourneyProjection> JourneyProjections => this.Set<JourneyProjection>();

    public DbSet<OutboxMessage> OutboxMessages => this.Set<OutboxMessage>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        var totals = modelBuilder.Entity<DailyTotal>();
        totals.HasKey(day => new { day.UserId, day.CalendarDate });
        totals.Property(day => day.TotalDistanceKm).HasPrecision(20, 2);
        totals.ToTable(table => table.HasCheckConstraint("CK_Total_NonNegative", "\"TotalDistanceKm\" >= 0"));

        modelBuilder.Entity<DailyReward>().HasKey(reward => new { reward.UserId, reward.CalendarDate });

        var journeys = modelBuilder.Entity<JourneyProjection>();
        journeys.HasKey(item => item.JourneyId);
        journeys.Property(item => item.UserId);
        journeys.Property(item => item.CalendarDate);
        journeys.Property(item => item.DistanceKm).HasPrecision(12, 2);
        journeys.ToTable(table => table.HasCheckConstraint("CK_Projection_Distance", "\"DistanceKm\" > 0"));

        ProcessedEvent.Configure(modelBuilder);
        var messages = modelBuilder.Entity<OutboxMessage>();
        messages.HasKey(message => message.EventId);
        messages.Property(message => message.Payload).HasColumnType("jsonb");
        messages.HasIndex(message => message.NextRetry).HasFilter("\"PublishedAt\" IS NULL");
    }
}
