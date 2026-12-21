using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Npgsql;
using Xunit;
using static Navigation.IntegrationTests.MessagingFixture;

namespace Navigation.IntegrationTests;

// A separate broker keeps deliberate outages isolated from the normal delivery tests.
public sealed class RecoveryTests(MessagingFixture fixture) : IClassFixture<MessagingFixture>
{
    private const string Header = "X-Correlation-ID";

    [Fact]
    public async Task RestartsDoNotDuplicateRewards()
    {
        var hosts = fixture.Hosts;
        await using var gateway = new WebApplicationFactory<Gateway.Program>().WithWebHostBuilder(builder =>
        {
            builder.UseSetting("ReverseProxy:Clusters:identity:Destinations:primary:Address", hosts.Client.BaseAddress!.AbsoluteUri);
            builder.UseSetting("ReverseProxy:Clusters:journeys:Destinations:primary:Address", hosts.JourneyClient.BaseAddress!.AbsoluteUri);
        });
        using var client = gateway.CreateClient();
        using var worker = fixture.CreateWorkerClient();
        var user = await this.RegisterAsync(client);
        await CreateAsync(client, 18m, "first");
        await this.WaitForTotalAsync(user, 18m);

        await fixture.SetBrokerRunningAsync(false);
        Guid trigger;
        try
        {
            await EventuallyAsync(async () => (await worker.GetAsync("/readyz")).StatusCode == HttpStatusCode.ServiceUnavailable);
            Assert.Equal("Healthy", await worker.GetStringAsync("/healthz"));

            // Each host notices the connection closing independently.
            await EventuallyAsync(async () => await hosts.Client.GetStringAsync("/readyz") == "Degraded");
            await EventuallyAsync(async () => await hosts.JourneyClient.GetStringAsync("/readyz") == "Degraded");
            Assert.Equal("Degraded", await client.GetStringAsync("/readyz"));
            trigger = await CreateAsync(client, 3m, "during-outage");
            Assert.Equal(false, await PublishedAsync(hosts.JourneyConnection, "during-outage"));
        }
        finally
        {
            await fixture.SetBrokerRunningAsync(true);
        }

        await EventuallyAsync(async () => (await worker.GetAsync("/readyz")).IsSuccessStatusCode);
        await EventuallyAsync(async () => await client.GetStringAsync("/readyz") == "Healthy");
        await EventuallyAsync(async () => await PublishedAsync(hosts.RewardsConnection, "during-outage") is true);
        Assert.Equal(true, await PublishedAsync(hosts.JourneyConnection, "during-outage"));
        await EventuallyAsync(async () =>
            (await client.GetFromJsonAsync<JsonElement>($"/api/journeys/{trigger}")).GetProperty("isDailyGoalAchieved").GetBoolean());
        await this.WaitForTotalAsync(user, 21m);

        await fixture.StopWorkersAsync();
        await CreateAsync(client, 3m, "workers-offline");
        await EventuallyAsync(async () => await PublishedAsync(hosts.JourneyConnection, "workers-offline") is true);
        await this.WaitForTotalAsync(user, 21m);
        await fixture.StartWorkersAsync();
        await this.WaitForTotalAsync(user, 24m);

        await using var database = new NpgsqlConnection(hosts.RewardsConnection);
        await database.OpenAsync();
        const string sql = """
            SELECT "TriggerJourneyId" FROM "DailyRewards" WHERE "UserId" = @id
            """;
        await using var command = new NpgsqlCommand(sql, database);
        command.Parameters.AddWithValue("id", user);
        await using var reader = await command.ExecuteReaderAsync();
        Assert.True(await reader.ReadAsync());
        Assert.Equal(trigger, reader.GetGuid(0));
        Assert.False(await reader.ReadAsync());
    }

    private static async Task<Guid> CreateAsync(HttpClient client, decimal distance, string correlation)
    {
        var input = new
        {
            startLocation = "Tirana",
            arrivalLocation = "Durres",
            startTime = "2025-01-02T09:00:00Z",
            arrivalTime = "2025-01-02T10:00:00Z",
            transportationType = "Train",
            distanceKm = distance,
        };
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/journeys");
        request.Headers.Add(Header, correlation);
        request.Content = JsonContent.Create(input);
        using var response = await client.SendAsync(request);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        Assert.Equal(correlation, Assert.Single(response.Headers.GetValues(Header)));
        return (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
    }

    private static async Task<bool?> PublishedAsync(string connection, string correlation)
    {
        await using var database = new NpgsqlConnection(connection);
        await database.OpenAsync();
        const string sql = """
            SELECT "PublishedAt" IS NOT NULL FROM "OutboxMessages"
            WHERE "CorrelationId" = @correlation AND "Payload"->>'CorrelationId' = @correlation
            """;
        await using var command = new NpgsqlCommand(sql, database);
        command.Parameters.AddWithValue("correlation", correlation);
        return (bool?)await command.ExecuteScalarAsync();
    }

    private async Task<Guid> RegisterAsync(HttpClient client)
    {
        var input = new { email = $"{Guid.NewGuid():N}@tests.invalid", password = fixture.Hosts.Password };
        using var registration = await client.PostAsJsonAsync("/api/auth/register", input);
        registration.EnsureSuccessStatusCode();
        using var login = await client.PostAsJsonAsync("/api/auth/login", input);
        login.EnsureSuccessStatusCode();
        var token = (await login.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("accessToken").GetString();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return (await registration.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("userId").GetGuid();
    }

    private async Task WaitForTotalAsync(Guid user, decimal expected)
    {
        await using var database = new NpgsqlConnection(fixture.Hosts.RewardsConnection);
        await database.OpenAsync();
        const string sql = """
            SELECT "TotalDistanceKm" FROM "DailyTotals" WHERE "UserId" = @id
            """;
        await using var command = new NpgsqlCommand(sql, database);
        command.Parameters.AddWithValue("id", user);
        await EventuallyAsync(async () => await command.ExecuteScalarAsync() is decimal total && total == expected);
    }
}
