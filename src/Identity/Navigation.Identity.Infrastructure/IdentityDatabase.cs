using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using Navigation.Identity.Domain;

namespace Navigation.Identity.Infrastructure;

public sealed class IdentityDatabase(DbContextOptions<IdentityDatabase> options)
    : IdentityDbContext<ApplicationUser, IdentityRole<Guid>, Guid>(options)
{
    public DbSet<Session> Sessions => this.Set<Session>();

    public DbSet<UserStatusAudit> UserStatusAudits => this.Set<UserStatusAudit>();

    public DbSet<OutboxMessage> OutboxMessages => this.Set<OutboxMessage>();

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);
        var users = builder.Entity<ApplicationUser>();
        users.Property(user => user.NormalizedEmail).IsRequired();
        users.HasIndex(user => user.NormalizedEmail).IsUnique();
        users.Property(user => user.Status).HasConversion<string>().HasMaxLength(32);

        var sessions = builder.Entity<Session>();
        sessions.HasOne<ApplicationUser>().WithMany().HasForeignKey(session => session.UserId);

        var audits = builder.Entity<UserStatusAudit>();
        audits.Property(audit => audit.PreviousStatus).HasConversion<string>().HasMaxLength(32);
        audits.Property(audit => audit.NewStatus).HasConversion<string>().HasMaxLength(32);
        audits.HasOne<ApplicationUser>().WithMany().HasForeignKey(audit => audit.UserId).OnDelete(DeleteBehavior.Restrict);
        audits.HasOne<ApplicationUser>().WithMany().HasForeignKey(audit => audit.ActorId).OnDelete(DeleteBehavior.Restrict);

        var outbox = builder.Entity<OutboxMessage>();
        outbox.HasKey(message => message.EventId);
        outbox.Property(message => message.Payload).HasColumnType("jsonb");
        outbox.HasIndex(message => message.NextRetry).HasFilter("\"PublishedAt\" IS NULL");
    }
}
