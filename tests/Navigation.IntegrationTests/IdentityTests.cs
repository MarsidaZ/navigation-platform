using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.IdentityModel.JsonWebTokens;
using Npgsql;
using Xunit;

namespace Navigation.IntegrationTests;

[Collection("Identity")]
public sealed class IdentityTests(IdentityFixture fixture)
{
    [Fact]
    public async Task RegisterValidatesInputAndEnforcesNormalizedEmailAndUserRole()
    {
        var email = NewEmail();
        using var weak = await fixture.Client.PostAsJsonAsync("/api/auth/register", new { email, password = "short" });
        Assert.Equal(HttpStatusCode.BadRequest, weak.StatusCode);
        using var invalid = await fixture.Client.PostAsJsonAsync("/api/auth/register", new { email = "bad", password = fixture.Password });
        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);

        var id = await this.RegisterAsync(email);
        using var duplicate = await fixture.Client.PostAsJsonAsync(
            "/api/auth/register", new { email = email.ToUpperInvariant(), password = fixture.Password });
        Assert.Equal(HttpStatusCode.Conflict, duplicate.StatusCode);
        var token = await this.LoginAsync(email);
        var jwt = new JsonWebToken(token);
        Assert.Equal("RS256", jwt.Alg);
        Assert.Equal(id.ToString(), jwt.Subject);
        Assert.Equal("User", jwt.GetClaim("role").Value);
        Assert.Equal("navigation.identity", jwt.Issuer);
        Assert.Contains("navigation.api", jwt.Audiences);
        Assert.NotEmpty(jwt.Id);
        Assert.Equal(TimeSpan.FromMinutes(15), jwt.ValidTo - jwt.ValidFrom);
        Assert.Equal(HttpStatusCode.Forbidden, await this.PatchAsync(id, "Suspended", token));
    }

    [Fact]
    public async Task LogoutOnlyRevokesCurrentSessionAndCannotBeReplayed()
    {
        var email = NewEmail();
        var userId = await this.RegisterAsync(email);
        var first = await this.LoginAsync(email);
        var second = await this.LoginAsync(email);
        var sessionId = Guid.Parse(new JsonWebToken(first).GetClaim("sid").Value);

        using var missingKey = await fixture.Client.PostAsJsonAsync("/internal/sessions/validate", new { userId, sessionId });
        Assert.Equal(HttpStatusCode.Unauthorized, missingKey.StatusCode);
        Assert.True(await this.ValidateAsync("sessions", new { userId, sessionId }));
        Assert.False(await this.ValidateAsync("sessions", new { userId = Guid.NewGuid(), sessionId }));
        Assert.Equal(HttpStatusCode.Unauthorized, await this.LogoutAsync(first + "a"));
        Assert.Equal(HttpStatusCode.NoContent, await this.LogoutAsync(first));
        Assert.False(await this.ValidateAsync("sessions", new { userId, sessionId }));
        Assert.Equal(HttpStatusCode.Unauthorized, await this.LogoutAsync(first));
        Assert.Equal(HttpStatusCode.NoContent, await this.LogoutAsync(second));
    }

    [Theory]
    [InlineData("Suspended")]
    [InlineData("Deactivated")]
    public async Task BlockingRevokesAllSessionsAndWritesOneAuditAndEvent(string status)
    {
        var email = NewEmail();
        var userId = await this.RegisterAsync(email);
        var first = await this.LoginAsync(email);
        var second = await this.LoginAsync(email);
        var admin = await this.LoginAsync(fixture.AdminEmail);
        var actor = Guid.Parse(new JsonWebToken(admin).Subject);
        var recipients = new { userIds = new[] { userId, actor } };
        Assert.True(await this.ValidateAsync("users", recipients));
        Assert.False(await this.ValidateAsync("users", new { userIds = new[] { userId, Guid.NewGuid() } }));

        Assert.Equal(HttpStatusCode.Forbidden, await this.PatchAsync(actor, status, admin));
        Assert.Equal(HttpStatusCode.BadRequest, await this.PatchAsync(userId, "1", admin));
        Assert.Equal(HttpStatusCode.NotFound, await this.PatchAsync(Guid.NewGuid(), status, admin));
        var updates = await Task.WhenAll(this.PatchAsync(userId, status, admin), this.PatchAsync(userId, status, admin));
        Assert.All(updates, code => Assert.Equal(HttpStatusCode.NoContent, code));
        Assert.False(await this.ValidateAsync("users", recipients));
        Assert.Equal(HttpStatusCode.Unauthorized, await this.LogoutAsync(first));
        using var bad = await fixture.Client.PostAsJsonAsync("/api/auth/login", new { email, password = Guid.NewGuid().ToString() });
        Assert.Equal(HttpStatusCode.Unauthorized, bad.StatusCode);
        using var blocked = await fixture.Client.PostAsJsonAsync("/api/auth/login", new { email, password = fixture.Password });
        Assert.Equal(HttpStatusCode.Forbidden, blocked.StatusCode);
        Assert.Contains(status, await blocked.Content.ReadAsStringAsync(), StringComparison.Ordinal);

        await this.AssertStatusRecordsAsync(userId, actor, status);
        Assert.Equal(HttpStatusCode.NoContent, await this.PatchAsync(userId, "Active", admin));
        Assert.Equal(HttpStatusCode.Unauthorized, await this.LogoutAsync(second));
        Assert.Equal(HttpStatusCode.NoContent, await this.LogoutAsync(await this.LoginAsync(email)));
    }

    [Fact]
    public async Task OutboxFailureRollsBackStatusRevocationAndAudit()
    {
        var email = NewEmail();
        var userId = await this.RegisterAsync(email);
        var token = await this.LoginAsync(email);
        var admin = await this.LoginAsync(fixture.AdminEmail);
        await using var connection = new NpgsqlConnection(fixture.ConnectionString);
        await connection.OpenAsync();

        // Reject only this account's event in the disposable test database.
        var sql = $"""
            ALTER TABLE "OutboxMessages" ADD CONSTRAINT "reject_{userId:N}"
            CHECK (("Payload"->'Payload'->>'UserId')::uuid <> '{userId:D}'::uuid)
            """;
        await using var constraint = new NpgsqlCommand(sql, connection);
        await constraint.ExecuteNonQueryAsync();
        Assert.Equal(HttpStatusCode.InternalServerError, await this.PatchAsync(userId, "Suspended", admin));
        Assert.Equal(HttpStatusCode.NoContent, await this.LogoutAsync(token));
        await using var count = new NpgsqlCommand(
            """SELECT COUNT(*) FROM "UserStatusAudits" WHERE "UserId" = @userId""", connection);
        count.Parameters.AddWithValue("userId", userId);
        Assert.Equal(0L, await count.ExecuteScalarAsync());
    }

    [Fact]
    public async Task GatewayLimitsLoginAcrossCaseAndTrailingSlashVariants()
    {
        await using var gateway = new WebApplicationFactory<Gateway.Program>().WithWebHostBuilder(builder =>
            builder.UseSetting("ReverseProxy:Clusters:identity:Destinations:primary:Address", fixture.Client.BaseAddress!.AbsoluteUri));
        using var client = gateway.CreateClient();
        var login = new { email = NewEmail(), password = fixture.Password };
        for (int i = 0; i < 5; i++)
        {
            using var attempt = await client.PostAsJsonAsync("/api/auth/login", login);
            Assert.Equal(HttpStatusCode.Unauthorized, attempt.StatusCode);
        }

        client.DefaultRequestHeaders.Add("X-Forwarded-For", "192.0.2.1");
        using var limited = await client.PostAsJsonAsync("/API/AUTH/LOGIN/", login);
        Assert.Equal(HttpStatusCode.TooManyRequests, limited.StatusCode);
        using var internalRequest = await client.PostAsJsonAsync("/internal/sessions/validate", new { });
        Assert.Equal(HttpStatusCode.NotFound, internalRequest.StatusCode);
        using var registration = await client.PostAsJsonAsync("/api/auth/register", login);
        Assert.Equal(HttpStatusCode.Created, registration.StatusCode);
    }

    private static string NewEmail() => $"{Guid.NewGuid():N}@tests.invalid";

    private async Task<Guid> RegisterAsync(string email)
    {
        using var result = await fixture.Client.PostAsJsonAsync(
            "/api/auth/register", new { email, password = fixture.Password, role = "Admin", status = "Suspended" });
        Assert.Equal(HttpStatusCode.Created, result.StatusCode);
        return (await result.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("userId").GetGuid();
    }

    private async Task<string> LoginAsync(string email)
    {
        using var result = await fixture.Client.PostAsJsonAsync("/api/auth/login", new { email, password = fixture.Password });
        Assert.Equal(HttpStatusCode.OK, result.StatusCode);
        return (await result.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("accessToken").GetString()!;
    }

    private async Task<HttpStatusCode> LogoutAsync(string token)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/auth/logout");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        using var result = await fixture.Client.SendAsync(request);
        return result.StatusCode;
    }

    private async Task<HttpStatusCode> PatchAsync(Guid id, string status, string token)
    {
        using var request = new HttpRequestMessage(HttpMethod.Patch, $"/admin/users/{id}/status");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        request.Content = JsonContent.Create(new { status });
        using var result = await fixture.Client.SendAsync(request);
        return result.StatusCode;
    }

    private async Task<bool> ValidateAsync(string resource, object input)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, $"/internal/{resource}/validate");
        request.Headers.Add("X-Service-Key", fixture.ServiceKey);
        request.Content = JsonContent.Create(input);
        using var result = await fixture.Client.SendAsync(request);
        result.EnsureSuccessStatusCode();
        return (await result.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("valid").GetBoolean();
    }

    private async Task AssertStatusRecordsAsync(Guid userId, Guid actor, string status)
    {
        await using var connection = new NpgsqlConnection(fixture.ConnectionString);
        await connection.OpenAsync();
        const string sql = """
            SELECT a."ActorId", a."PreviousStatus", a."NewStatus", o."EventId", o."Payload", o."PublishedAt"
            FROM "UserStatusAudits" a
            JOIN "OutboxMessages" o ON (o."Payload"->'Payload'->>'UserId')::uuid = a."UserId"
            WHERE a."UserId" = @userId
            """;
        await using var command = new NpgsqlCommand(sql, connection);
        command.Parameters.AddWithValue("userId", userId);
        await using var reader = await command.ExecuteReaderAsync();
        Assert.True(await reader.ReadAsync());
        Assert.Equal(actor, reader.GetGuid(0));
        Assert.Equal("Active", reader.GetString(1));
        Assert.Equal(status, reader.GetString(2));
        var envelope = JsonSerializer.Deserialize<JsonElement>(reader.GetString(4));
        Assert.Equal(reader.GetGuid(3), envelope.GetProperty("EventId").GetGuid());
        Assert.Equal("UserStatusChanged", envelope.GetProperty("Type").GetString());
        Assert.Equal(1, envelope.GetProperty("Version").GetInt32());
        Assert.Equal(status, envelope.GetProperty("Payload").GetProperty("NewStatus").GetString());
        Assert.True(reader.IsDBNull(5));
        Assert.False(await reader.ReadAsync());
    }
}
