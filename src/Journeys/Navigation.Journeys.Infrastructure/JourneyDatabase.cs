using Microsoft.EntityFrameworkCore;
using Navigation.Journeys.Domain;
using Navigation.Messaging;

namespace Navigation.Journeys.Infrastructure;

public sealed class JourneyDatabase(DbContextOptions<JourneyDatabase> options) : DbContext(options)
{
    public DbSet<Journey> Journeys => this.Set<Journey>();

    public DbSet<JourneyShare> JourneyShares => this.Set<JourneyShare>();

    public DbSet<PublicLink> PublicLinks => this.Set<PublicLink>();

    public DbSet<ShareAudit> ShareAudits => this.Set<ShareAudit>();

    public DbSet<OutboxMessage> OutboxMessages => this.Set<OutboxMessage>();

    // Sharing changes and deletion lock the same row until the caller commits.
    internal Task<Journey?> LockOwnedJourneyAsync(Guid userId, Guid journeyId, CancellationToken cancellationToken) =>
        this.Journeys.FromSql($"""
            SELECT * FROM "Journeys"
            WHERE "Id" = {journeyId} AND "UserId" = {userId} AND "DeletedAt" IS NULL
            FOR UPDATE
            """).SingleOrDefaultAsync(cancellationToken);

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        var journeys = modelBuilder.Entity<Journey>();
        journeys.Property(item => item.TransportationType).HasConversion<string>().HasMaxLength(32);
        journeys.Property(item => item.DistanceKm).HasPrecision(12, 2);
        journeys.Property(item => item.DeletedAt).IsConcurrencyToken();
        journeys.HasQueryFilter(item => item.DeletedAt == null);
        journeys.HasIndex(item => new { item.UserId, item.ArrivalTime, item.Id });
        journeys.HasIndex(item => new { item.ArrivalTime, item.Id });
        journeys.ToTable(table =>
        {
            table.HasCheckConstraint("CK_Journey_Distance", "\"DistanceKm\" > 0");
            table.HasCheckConstraint("CK_Journey_Time", "\"ArrivalTime\" > \"StartTime\"");
        });

        var shares = modelBuilder.Entity<JourneyShare>();
        shares.HasKey(share => new { share.JourneyId, share.RecipientUserId });
        shares.HasIndex(share => share.RecipientUserId);
        shares.HasOne<Journey>().WithMany().HasForeignKey(share => share.JourneyId).OnDelete(DeleteBehavior.Restrict);

        var links = modelBuilder.Entity<PublicLink>();
        links.Property(link => link.TokenHash).HasMaxLength(64);
        links.HasIndex(link => link.TokenHash).IsUnique();
        links.HasIndex(link => link.JourneyId).IsUnique().HasFilter("\"RevokedAt\" IS NULL");
        links.HasOne<Journey>().WithMany().HasForeignKey(link => link.JourneyId).OnDelete(DeleteBehavior.Restrict);

        var audits = modelBuilder.Entity<ShareAudit>();
        audits.Property(audit => audit.Action).HasMaxLength(32);
        audits.HasOne<Journey>().WithMany().HasForeignKey(audit => audit.JourneyId).OnDelete(DeleteBehavior.Restrict);

        ProcessedEvent.Configure(modelBuilder);
        var messages = modelBuilder.Entity<OutboxMessage>();
        messages.HasKey(message => message.EventId);
        messages.Property(message => message.Payload).HasColumnType("jsonb");
        messages.HasIndex(message => message.NextRetry).HasFilter("\"PublishedAt\" IS NULL");
    }
}
