using System.Net;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Xunit;
using Yarp.ReverseProxy.Configuration;

namespace Navigation.IntegrationTests;

[Collection("Identity")]
public sealed class HostTests(IdentityFixture identity)
{
    [Fact]
    public async Task HostsReportHealthAndGatewayChecksBothApis()
    {
        await using var journeys = new WebApplicationFactory<Journeys.Api.Program>();
        await using var rewards = new WebApplicationFactory<Rewards.Worker.Program>();
        journeys.UseKestrel(0);
        var identityClient = identity.Client;
        using var journeysClient = journeys.CreateClient();
        using var rewardsClient = rewards.CreateClient();
        await using var gateway = new WebApplicationFactory<Gateway.Program>()
            .WithWebHostBuilder(builder =>
            {
                builder.UseSetting("ReverseProxy:Clusters:identity:Destinations:primary:Address", identityClient.BaseAddress!.AbsoluteUri);
                builder.UseSetting("ReverseProxy:Clusters:journeys:Destinations:primary:Address", journeysClient.BaseAddress!.AbsoluteUri);
            });

        using var gatewayClient = gateway.CreateClient();
        foreach (var client in new[] { identityClient, journeysClient, rewardsClient, gatewayClient })
        {
            Assert.Equal("Healthy", await client.GetStringAsync("/healthz"));
            Assert.Equal("Healthy", await client.GetStringAsync("/readyz"));
        }
    }

    [Fact]
    public async Task GatewayExposesOnlyPublicRoutes()
    {
        await using var gateway = new WebApplicationFactory<Gateway.Program>();
        using var gatewayClient = gateway.CreateClient();
        var proxy = gateway.Services.GetRequiredService<IProxyConfigProvider>().GetConfig();
        var routes = proxy.Routes.ToDictionary(route => route.Match.Path!, route => route.ClusterId);
        Assert.Equal(9, routes.Count);
        Assert.Equal("identity", routes["/swagger/identity/{**rest}"]);
        Assert.Equal("journeys", routes["/swagger/journeys/{**rest}"]);
        Assert.Equal("identity", routes["/api/auth/login"]);
        Assert.Equal("identity", routes["/api/auth/{**rest}"]);
        Assert.Equal("identity", routes["/admin/users/{**rest}"]);
        Assert.Equal("journeys", routes["/api/journeys/{**rest}"]);
        Assert.Equal("journeys", routes["/api/public/journeys/{**rest}"]);
        Assert.Equal("journeys", routes["/admin/journeys/{**rest}"]);
        Assert.Equal("journeys", routes["/admin/statistics/{**rest}"]);
        using var result = await gatewayClient.GetAsync("/internal/sessions");
        Assert.Equal(HttpStatusCode.NotFound, result.StatusCode);
    }

    [Fact]
    public async Task ApiOutageFailsReadinessOnly()
    {
        await using var gateway = new WebApplicationFactory<Gateway.Program>()
            .WithWebHostBuilder(builder =>
            {
                builder.UseSetting("Logging:EventLog:LogLevel:Default", "None");
                builder.UseSetting("ReverseProxy:Clusters:identity:Destinations:primary:Address", "http://127.0.0.1:0/");
            });
        using var gatewayClient = gateway.CreateClient();
        using var readiness = await gatewayClient.GetAsync("/readyz");
        Assert.Equal(HttpStatusCode.ServiceUnavailable, readiness.StatusCode);
        Assert.Equal("Healthy", await gatewayClient.GetStringAsync("/healthz"));
    }
}
