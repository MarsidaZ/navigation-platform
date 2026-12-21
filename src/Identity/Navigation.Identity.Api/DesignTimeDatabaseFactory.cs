using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using Navigation.Identity.Infrastructure;

namespace Navigation.Identity.Api;

public sealed class DesignTimeDatabaseFactory : IDesignTimeDbContextFactory<IdentityDatabase>
{
    public IdentityDatabase CreateDbContext(string[] args) =>
        new(new DbContextOptionsBuilder<IdentityDatabase>().UseNpgsql().Options);
}
