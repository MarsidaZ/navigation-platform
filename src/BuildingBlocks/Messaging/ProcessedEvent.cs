using Microsoft.EntityFrameworkCore;

namespace Navigation.Messaging;

internal sealed record ProcessedEvent(string Consumer, Guid EventId)
{
    public static void Configure(ModelBuilder modelBuilder) =>
        modelBuilder.Entity<ProcessedEvent>().ToTable("ProcessedEvents").HasKey(item => new { item.Consumer, item.EventId });

    public static async Task<bool> TryClaimAsync(
        DbContext database, string consumer, Guid eventId, CancellationToken cancellationToken)
    {
        var rowsInserted = await database.Database.ExecuteSqlAsync(
            $"""
            INSERT INTO "ProcessedEvents" ("Consumer", "EventId") VALUES ({consumer}, {eventId})
            ON CONFLICT DO NOTHING
            """,
            cancellationToken);
        return rowsInserted == 1;
    }
}
