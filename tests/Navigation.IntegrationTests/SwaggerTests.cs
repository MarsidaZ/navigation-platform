using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Xunit;

namespace Navigation.IntegrationTests;

[Collection("Identity")]
public sealed class SwaggerTests(IdentityFixture fixture)
{
    [Fact]
    public async Task GatewayDocumentsOnlyPublicApis()
    {
        await using var gateway = new WebApplicationFactory<Gateway.Program>().WithWebHostBuilder(builder =>
        {
            builder.UseSetting("ReverseProxy:Clusters:identity:Destinations:primary:Address", fixture.Client.BaseAddress!.AbsoluteUri);
            builder.UseSetting("ReverseProxy:Clusters:journeys:Destinations:primary:Address", fixture.JourneyClient.BaseAddress!.AbsoluteUri);
        });
        using var client = gateway.CreateClient();
        foreach (var service in new[] { "identity", "journeys" })
        {
            var ui = await client.GetStringAsync($"/swagger/{service}/index.html");
            Assert.Contains("swagger-ui", ui, StringComparison.OrdinalIgnoreCase);
            using var script = await client.GetAsync($"/swagger/{service}/swagger-ui-bundle.js");
            Assert.Equal(HttpStatusCode.OK, script.StatusCode);
            var spec = await client.GetFromJsonAsync<JsonElement>($"/swagger/{service}/v1/swagger.json");
            var bearer = spec.GetProperty("components").GetProperty("securitySchemes").GetProperty("Bearer");
            Assert.Equal("bearer", bearer.GetProperty("scheme").GetString());
            var paths = spec.GetProperty("paths");
            var count = 0;
            foreach (var path in paths.EnumerateObject())
            {
                Assert.False(path.Name.StartsWith("/internal", StringComparison.OrdinalIgnoreCase));
                foreach (var method in path.Value.EnumerateObject())
                {
                    var operation = method.Value;
                    Assert.False(string.IsNullOrWhiteSpace(operation.GetProperty("summary").GetString()));
                    var anonymous = path.Name is "/api/auth/login" or "/api/auth/register" or "/api/public/journeys/{token}";
                    var secured = operation.TryGetProperty("security", out var security) && security.GetArrayLength() > 0;
                    Assert.Equal(!anonymous, secured);
                    if (secured)
                    {
                        Assert.True(security[0].TryGetProperty("Bearer", out _));
                    }

                    count++;
                }
            }

            Assert.Equal(service == "identity" ? 4 : 12, count);
            if (service == "journeys")
            {
                var create = paths.GetProperty("/api/journeys").GetProperty("post");
                var json = create.GetProperty("requestBody").GetProperty("content").GetProperty("application/json");
                Assert.Equal(20.01m, json.GetProperty("example").GetProperty("distanceKm").GetDecimal());
                var report = paths.GetProperty("/admin/statistics/monthly").GetProperty("get");
                var headers = report.GetProperty("responses").GetProperty("200").GetProperty("headers");
                Assert.True(headers.TryGetProperty("X-Total-Count", out _));
                var link = paths.GetProperty("/api/public/journeys/{token}").GetProperty("get");
                Assert.True(link.GetProperty("responses").TryGetProperty("410", out _));
            }
        }

        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync("/swagger/internal/v1/swagger.json")).StatusCode);
    }
}
