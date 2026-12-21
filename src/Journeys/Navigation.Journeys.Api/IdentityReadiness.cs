using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace Navigation.Journeys.Api;

internal sealed class IdentityReadiness(IHttpClientFactory clients) : IHealthCheck
{
    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken)
    {
        using var client = clients.CreateClient("IdentityReadiness");
        using var response = await client.GetAsync("readyz", cancellationToken);
        return response.IsSuccessStatusCode
            ? HealthCheckResult.Healthy()
            : HealthCheckResult.Unhealthy("Identity is unavailable.");
    }
}
