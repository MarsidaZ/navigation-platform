using System.Globalization;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Xunit;

namespace Navigation.IntegrationTests;

[Collection("Console")]
public sealed class LoggingTests
{
    [Fact]
    public async Task RequestLogsExcludeSecrets()
    {
        var original = Console.Out;
        using var output = new StringWriter(CultureInfo.InvariantCulture);
        var token = Guid.NewGuid().ToString("N");
        var secret = Guid.NewGuid().ToString("N");
        var correlation = Guid.NewGuid().ToString("N");
        try
        {
            Console.SetOut(output);
            await using var gateway = new WebApplicationFactory<Gateway.Program>().WithWebHostBuilder(builder =>
                builder.UseSetting("ReverseProxy:Clusters:journeys:Destinations:primary:Address", "http://127.0.0.1:0/"));
            using var client = gateway.CreateClient();
            client.DefaultRequestHeaders.Add("X-Correlation-ID", correlation);
            client.DefaultRequestHeaders.Add("Authorization", $"Bearer {secret}");
            using var response = await client.GetAsync($"/api/public/journeys/{token}?key={secret}");
            Assert.Equal(correlation, Assert.Single(response.Headers.GetValues("X-Correlation-ID")));
        }
        finally
        {
            Console.SetOut(original);
        }

        var logs = output.ToString();
        Assert.DoesNotContain(token, logs, StringComparison.Ordinal);
        Assert.DoesNotContain(secret, logs, StringComparison.Ordinal);
        var entry = Assert.Single(logs.Split('\n'), line => line.Contains(correlation, StringComparison.Ordinal));
        using var document = JsonDocument.Parse(entry);
        var root = document.RootElement;
        Assert.Equal(correlation, root.GetProperty("CorrelationId").GetString());
        Assert.Equal("Navigation.Gateway", root.GetProperty("Service").GetString());
        Assert.False(root.TryGetProperty("RequestPath", out _));
        Assert.True(root.TryGetProperty("StatusCode", out _));
    }
}
