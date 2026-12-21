using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using Navigation.Rewards.Infrastructure;

namespace Navigation.Rewards.Worker;

public sealed class DesignTimeDatabaseFactory : IDesignTimeDbContextFactory<RewardDatabase>
{
    public RewardDatabase CreateDbContext(string[] args) =>
        new(new DbContextOptionsBuilder<RewardDatabase>().UseNpgsql().Options);
}
