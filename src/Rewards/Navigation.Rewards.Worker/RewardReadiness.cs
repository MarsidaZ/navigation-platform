using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Navigation.Rewards.Infrastructure;

namespace Navigation.Rewards.Worker;

internal sealed class RewardReadiness(RewardDatabase database, IServiceProvider services) : IHealthCheck
{
    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken) =>
        RewardServices.IsBrokerReady(services)
        && await database.Database.CanConnectAsync(cancellationToken)
        && !(await database.Database.GetPendingMigrationsAsync(cancellationToken)).Any()
            ? HealthCheckResult.Healthy()
            : HealthCheckResult.Unhealthy();
}
