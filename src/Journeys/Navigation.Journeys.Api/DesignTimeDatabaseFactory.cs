using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using Navigation.Journeys.Infrastructure;

namespace Navigation.Journeys.Api;

public sealed class DesignTimeDatabaseFactory : IDesignTimeDbContextFactory<JourneyDatabase>
{
    public JourneyDatabase CreateDbContext(string[] args) =>
        new(new DbContextOptionsBuilder<JourneyDatabase>().UseNpgsql().Options);
}
