using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.IdentityModel.JsonWebTokens;
using Npgsql;
using Xunit;

namespace Navigation.IntegrationTests;

/// <summary>Journey lifecycle, permissions and reports against real PostgreSQL.</summary>
[Collection("Identity")]
public sealed partial class JourneyTests(IdentityFixture fixture)
{
    private const string Url = "/api/journeys";

    [Fact]
    public async Task CreateAndDeleteWriteOutboxEvents()
    {
        using var owner = await this.SignedInAsync();
        using var other = await this.SignedInAsync();
        var ownerId = OwnerId(owner);
        var id = await CreateAsync(owner, 13.51m, "2024-03-01T01:00:00+02:00");
        var path = $"{Url}/{id}";
        var item = await owner.GetFromJsonAsync<JsonElement>(path);
        Assert.Equal(ownerId, item.GetProperty("userId").GetGuid());
        Assert.False(item.GetProperty("isDailyGoalAchieved").GetBoolean());
        Assert.Equal("Train", item.GetProperty("transportationType").GetString());
        Assert.Equal(TimeSpan.Zero, item.GetProperty("arrivalTime").GetDateTimeOffset().Offset);
        Assert.Single(await owner.GetFromJsonAsync<JsonElement[]>(Url) ?? []);
        Assert.Empty(await other.GetFromJsonAsync<JsonElement[]>(Url) ?? []);
        Assert.Equal(HttpStatusCode.NotFound, (await other.GetAsync(path)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await other.DeleteAsync(path)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await other.GetAsync("/admin/journeys")).StatusCode);

        var responses = await Task.WhenAll(owner.DeleteAsync(path), owner.DeleteAsync(path));
        Assert.Contains(responses, response => response.StatusCode == HttpStatusCode.NoContent);
        Assert.Contains(responses, response => response.StatusCode == HttpStatusCode.NotFound);
        Assert.Equal(HttpStatusCode.NotFound, (await owner.GetAsync(path)).StatusCode);
        Assert.Empty(await owner.GetFromJsonAsync<JsonElement[]>(Url) ?? []);

        await using var db = new NpgsqlConnection(fixture.JourneyConnection);
        await db.OpenAsync();
        const string sql = """
            SELECT j."DeletedAt", o."Type", o."Payload", o."PublishedAt"
            FROM "Journeys" j JOIN "OutboxMessages" o ON (o."Payload"->'Payload'->>'JourneyId')::uuid = j."Id"
            WHERE j."Id" = @id ORDER BY o."Type"
            """;
        await using var command = new NpgsqlCommand(sql, db);
        command.Parameters.AddWithValue("id", id);
        await using var reader = await command.ExecuteReaderAsync();
        foreach (var name in new[] { "JourneyCreated", "JourneyDeleted" })
        {
            Assert.True(await reader.ReadAsync());
            Assert.False(reader.IsDBNull(0));
            Assert.Equal(name, reader.GetString(1));
            var envelope = JsonSerializer.Deserialize<JsonElement>(reader.GetString(2));
            Assert.Equal(name, envelope.GetProperty("Type").GetString());
            Assert.Equal(1, envelope.GetProperty("Version").GetInt32());
            Assert.NotEmpty(envelope.GetProperty("CorrelationId").GetString()!);
            var payload = envelope.GetProperty("Payload");
            Assert.Equal("2024-02-29", payload.GetProperty("CalendarDate").GetString());
            Assert.Equal(ownerId, payload.GetProperty("UserId").GetGuid());
            Assert.Equal(13.51m, payload.GetProperty("DistanceKm").GetDecimal());
            Assert.True(reader.IsDBNull(3));
        }

        Assert.False(await reader.ReadAsync());
    }

    [Fact]
    public async Task AdminReportsFilterBeforePaging()
    {
        using var admin = await this.SignedInAsync(admin: true);
        using var first = await this.SignedInAsync();
        using var second = await this.SignedInAsync();
        var id = OwnerId(first);
        await CreateAsync(first, 10m, "2023-05-01T00:00:00Z");
        var last = await CreateAsync(first, 3.21m, "2023-06-01T01:59:59+02:00");
        await CreateAsync(first, 50m, "2023-06-01T00:00:00Z");
        var deleted = await CreateAsync(first, 100m, "2023-05-20T00:00:00Z");
        await first.DeleteAsync($"{Url}/{deleted}");
        await CreateAsync(second, 6m, "2023-05-12T01:00:00Z", "Walking");

        var search = $"/admin/journeys?UserId={id}&TransportationType=Train&StartFrom=2023-04-30&StartTo=2023-05-31" +
            "&ArrivalFrom=2023-05-01&ArrivalTo=2023-05-31&Page=2&PageSize=1&OrderBy=DistanceKm&Direction=Desc";
        using var filtered = await admin.GetAsync(search);
        filtered.EnsureSuccessStatusCode();
        Assert.Equal("2", filtered.Headers.GetValues("X-Total-Count").Single());
        var row = Assert.Single(await filtered.Content.ReadFromJsonAsync<JsonElement[]>() ?? []);
        Assert.Equal(last, row.GetProperty("id").GetGuid());
        var walking = await admin.GetFromJsonAsync<JsonElement[]>(
            "/admin/journeys?TransportationType=Walking&ArrivalFrom=2023-05-01&ArrivalTo=2023-05-31");
        Assert.Equal(OwnerId(second), Assert.Single(walking ?? []).GetProperty("userId").GetGuid());
        var departed = await admin.GetFromJsonAsync<JsonElement[]>($"/admin/journeys?UserId={id}&StartTo=2023-04-30");
        Assert.Equal(10m, Assert.Single(departed ?? []).GetProperty("distanceKm").GetDecimal());

        const string monthly = "/admin/statistics/monthly?Year=2023&Month=5&PageSize=1&OrderBy=TotalDistanceKm&Direction=Desc";
        using var result = await admin.GetAsync(monthly);
        result.EnsureSuccessStatusCode();
        Assert.Equal("2", result.Headers.GetValues("X-Total-Count").Single());
        var total = Assert.Single(await result.Content.ReadFromJsonAsync<JsonElement[]>() ?? []);
        Assert.Equal(id, total.GetProperty("userId").GetGuid());
        Assert.Equal(13.21m, total.GetProperty("totalDistanceKm").GetDecimal());
        var next = Assert.Single(await admin.GetFromJsonAsync<JsonElement[]>(monthly + "&Page=2") ?? []);
        Assert.Equal(6m, next.GetProperty("totalDistanceKm").GetDecimal());
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.GetAsync("/admin/journeys?OrderBy=Invalid")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.GetAsync("/admin/statistics/monthly?Year=2024&Month=15")).StatusCode);
    }

    [Fact]
    public async Task AccessRequiresVerifiedSession()
    {
        using var owner = await this.SignedInAsync();
        Assert.Equal(HttpStatusCode.Unauthorized, (await fixture.JourneyClient.GetAsync(Url)).StatusCode);
        using var invalid = await owner.PostAsJsonAsync(Url, Input(5.001m, "2024-01-01T12:00:00Z"));
        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
        Assert.Empty(await owner.GetFromJsonAsync<JsonElement[]>(Url) ?? []);

        await using var offline = fixture.StartJourneys(new Uri("http://127.0.0.1:0/"));
        using var unavailable = offline.CreateClient();
        unavailable.DefaultRequestHeaders.Authorization = owner.DefaultRequestHeaders.Authorization;
        Assert.Equal("Healthy", await unavailable.GetStringAsync("/healthz"));
        Assert.Equal(HttpStatusCode.ServiceUnavailable, (await unavailable.GetAsync("/readyz")).StatusCode);
        Assert.Equal(HttpStatusCode.ServiceUnavailable, (await unavailable.GetAsync(Url)).StatusCode);

        using var logout = new HttpRequestMessage(HttpMethod.Post, "/api/auth/logout");
        logout.Headers.Authorization = owner.DefaultRequestHeaders.Authorization;
        Assert.Equal(HttpStatusCode.NoContent, (await fixture.Client.SendAsync(logout)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await owner.GetAsync(Url)).StatusCode);
    }

    [Fact]
    public async Task SuspensionBlocksExistingTokens()
    {
        using var admin = await this.SignedInAsync(admin: true);
        using var owner = await this.SignedInAsync();
        Assert.Equal(HttpStatusCode.OK, (await owner.GetAsync(Url)).StatusCode);
        using var suspend = new HttpRequestMessage(HttpMethod.Patch, $"/admin/users/{OwnerId(owner)}/status");
        suspend.Headers.Authorization = admin.DefaultRequestHeaders.Authorization;
        suspend.Content = JsonContent.Create(new { status = "Suspended" });
        using var response = await fixture.Client.SendAsync(suspend);
        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await owner.GetAsync(Url)).StatusCode);
    }

    [Fact]
    public async Task OutboxFailureRollsBackJourney()
    {
        using var owner = await this.SignedInAsync();
        var userId = OwnerId(owner);
        await using var db = new NpgsqlConnection(fixture.JourneyConnection);
        await db.OpenAsync();
        var sql = $"""
            ALTER TABLE "OutboxMessages" ADD CONSTRAINT "reject_{userId:N}"
            CHECK (("Payload"->'Payload'->>'UserId')::uuid <> '{userId:D}'::uuid)
            """;
        await using var command = new NpgsqlCommand(sql, db);
        await command.ExecuteNonQueryAsync();
        using var failed = await owner.PostAsJsonAsync(Url, Input(10m, "2024-01-01T12:00:00Z"));
        Assert.Equal(HttpStatusCode.InternalServerError, failed.StatusCode);
        var problem = await failed.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(500, problem.GetProperty("status").GetInt32());
        Assert.Equal(Assert.Single(failed.Headers.GetValues("X-Correlation-ID")), problem.GetProperty("correlationId").GetString());
        Assert.DoesNotContain("Npgsql", problem.GetRawText(), StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("OutboxMessages", problem.GetRawText(), StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("reject_", problem.GetRawText(), StringComparison.OrdinalIgnoreCase);
        Assert.Empty(await owner.GetFromJsonAsync<JsonElement[]>(Url) ?? []);
    }

    private static Guid OwnerId(HttpClient client) =>
        Guid.Parse(new JsonWebToken(client.DefaultRequestHeaders.Authorization!.Parameter!).Subject);

    private static object Input(decimal distanceKm, string arrival, string type = "Train")
    {
        var arrivalTime = DateTimeOffset.Parse(arrival, System.Globalization.CultureInfo.InvariantCulture);
        return new
        {
            startLocation = "Tirana",
            startTime = arrivalTime.AddHours(-1),
            arrivalLocation = "Durres",
            arrivalTime,
            transportationType = type,
            distanceKm,
            userId = Guid.NewGuid(),
            isDailyGoalAchieved = true,
        };
    }

    private static async Task<Guid> CreateAsync(HttpClient client, decimal km, string arrival, string type = "Train")
    {
        using var response = await client.PostAsJsonAsync(Url, Input(km, arrival, type));
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var id = (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
        Assert.Equal($"{Url}/{id}", response.Headers.Location?.OriginalString);
        return id;
    }

    private async Task<HttpClient> SignedInAsync(bool admin = false)
    {
        var email = admin ? fixture.AdminEmail : $"{Guid.NewGuid():N}@tests.invalid";
        var credentials = new { email, password = fixture.Password };
        if (!admin)
        {
            using var registration = await fixture.Client.PostAsJsonAsync("/api/auth/register", credentials);
            registration.EnsureSuccessStatusCode();
        }

        using var login = await fixture.Client.PostAsJsonAsync("/api/auth/login", credentials);
        login.EnsureSuccessStatusCode();
        var token = (await login.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("accessToken").GetString();
        var client = new HttpClient { BaseAddress = fixture.JourneyClient.BaseAddress };
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return client;
    }
}
