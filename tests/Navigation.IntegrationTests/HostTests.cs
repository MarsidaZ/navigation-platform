using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Http;
using Xunit;
using Yarp.ReverseProxy.Configuration;

namespace Navigation.IntegrationTests;

[Collection("Identity")]
public sealed class HostTests(IdentityFixture identity)
{
    [Fact]
    public async Task IdentityProbeForwardsCorrelationId()
    {
        var observer = new HeaderObserver();
        await using var journeys = identity.StartJourneys(identity.Client.BaseAddress!)
            .WithWebHostBuilder(builder => builder.ConfigureServices(services =>
                services.Configure<HttpClientFactoryOptions>("IdentityReadiness", options =>
                    options.HttpMessageHandlerBuilderActions.Add(handler => handler.AdditionalHandlers.Add(observer)))));
        using var client = journeys.CreateClient();
        client.DefaultRequestHeaders.Add("X-Correlation-ID", "internal-check");
        Assert.Equal("Healthy", await client.GetStringAsync("/readyz"));
        Assert.Equal("internal-check", observer.CorrelationId);
    }

    [Fact]
    public async Task GatewayErrorsKeepCorrelationId()
    {
        await using var gateway = new WebApplicationFactory<Gateway.Program>().WithWebHostBuilder(builder =>
            builder.UseSetting("ReverseProxy:Clusters:identity:Destinations:primary:Address", identity.Client.BaseAddress!.AbsoluteUri));
        using var client = gateway.CreateClient();
        const string header = "X-Correlation-ID";
        client.DefaultRequestHeaders.Add(header, "check-identity_42");
        using var invalid = await client.PostAsJsonAsync("/api/auth/register", new { email = "invalid", password = "short" });
        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
        Assert.Equal("check-identity_42", Assert.Single(invalid.Headers.GetValues(header)));
        var problem = await invalid.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("check-identity_42", problem.GetProperty("correlationId").GetString());
        Assert.Equal("application/problem+json", invalid.Content.Headers.ContentType?.MediaType);
        Assert.True(problem.TryGetProperty("errors", out _));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("spaces or/slashes")]
    [InlineData("01234567890123456789012345678901234567890123456789012345678901234")]
    [InlineData("multiple")]
    public async Task ReplacesInvalidCorrelationIds(string? supplied)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, "/unknown");
        if (supplied is not null)
        {
            request.Headers.Add("X-Correlation-ID", supplied);
            if (supplied == "multiple")
            {
                request.Headers.Add("X-Correlation-ID", "second");
            }
        }

        using var result = await identity.JourneyClient.SendAsync(request);
        Assert.Equal(HttpStatusCode.NotFound, result.StatusCode);
        var id = Assert.Single(result.Headers.GetValues("X-Correlation-ID"));
        Assert.True(Guid.TryParseExact(id, "N", out _));
        var problem = await result.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(id, problem.GetProperty("correlationId").GetString());
    }

    [Fact]
    public async Task AllHostsReportHealthy()
    {
        await using var rewards = identity.StartRewards();
        var identityClient = identity.Client;
        var journeysClient = identity.JourneyClient;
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

    private sealed class HeaderObserver : DelegatingHandler
    {
        public string? CorrelationId { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            this.CorrelationId = request.Headers.GetValues("X-Correlation-ID").Single();
            return base.SendAsync(request, cancellationToken);
        }
    }
}
