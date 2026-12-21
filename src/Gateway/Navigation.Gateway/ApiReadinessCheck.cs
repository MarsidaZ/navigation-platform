using Microsoft.Extensions.Diagnostics.HealthChecks;
using Yarp.ReverseProxy.Configuration;

namespace Navigation.Gateway;

internal sealed class ApiReadinessCheck(IProxyConfigProvider proxy, IHttpClientFactory clients) : IHealthCheck
{
    public async Task<HealthCheckResult> CheckHealthAsync(
        HealthCheckContext context,
        CancellationToken cancellationToken = default)
    {
        using var client = clients.CreateClient("Readiness");
        var clusters = proxy.GetConfig().Clusters;
        var hasDegradedApi = false;
        foreach (var clusterId in new[] { "identity", "journeys" })
        {
            var cluster = clusters.SingleOrDefault(item => item.ClusterId == clusterId);
            if (cluster?.Destinations is null || !cluster.Destinations.TryGetValue("primary", out var destination))
            {
                return HealthCheckResult.Unhealthy($"Missing destination for {clusterId}.");
            }

            using var response = await client.GetAsync(new Uri(new Uri(destination.Address), "readyz"), cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                return HealthCheckResult.Unhealthy($"{clusterId} is unavailable.");
            }

            hasDegradedApi |= await response.Content.ReadAsStringAsync(cancellationToken) == "Degraded";
        }

        return hasDegradedApi ? HealthCheckResult.Degraded() : HealthCheckResult.Healthy();
    }
}
