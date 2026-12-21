using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace Navigation.Observability;

internal sealed class BrokerReadiness(IServiceProvider services, Func<IServiceProvider, bool> isBrokerReady) : IHealthCheck
{
    public Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken) =>
        Task.FromResult(isBrokerReady(services)
            ? HealthCheckResult.Healthy()
            : HealthCheckResult.Degraded("Messages will remain in the outbox until the broker reconnects."));
}
