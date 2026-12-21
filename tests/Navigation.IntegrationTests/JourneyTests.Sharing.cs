using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Navigation.Journeys.Application;
using Npgsql;
using Xunit;

namespace Navigation.IntegrationTests;

/// <summary>Direct and public sharing, including access after revocation.</summary>
public sealed partial class JourneyTests
{
    [Fact]
    public async Task DirectSharesGrantReadOnlyAccess()
    {
        using var owner = await this.SignedInAsync();
        using var recipient = await this.SignedInAsync();
        using var other = await this.SignedInAsync();
        var recipientId = OwnerId(recipient);
        var id = await CreateAsync(owner, 3m, "2022-06-01T12:00:00Z");
        var path = $"{Url}/{id}";
        var share = $"{path}/share";
        var ids = new[] { recipientId, recipientId };
        var results = await Task.WhenAll(owner.PostAsJsonAsync(share, ids), owner.PostAsJsonAsync(share, ids));
        Assert.All(results, response => Assert.Equal(HttpStatusCode.NoContent, response.StatusCode));
        Assert.Equal(HttpStatusCode.OK, (await recipient.GetAsync(path)).StatusCode);
        Assert.Empty(await recipient.GetFromJsonAsync<JsonElement[]>(Url) ?? []);
        var visible = await recipient.GetFromJsonAsync<JsonElement[]>($"{Url}/shared");
        Assert.Equal(id, Assert.Single(visible ?? []).GetProperty("id").GetGuid());
        Assert.Empty(await other.GetFromJsonAsync<JsonElement[]>($"{Url}/shared") ?? []);
        Assert.Equal(HttpStatusCode.NotFound, (await other.GetAsync(path)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await recipient.DeleteAsync(path)).StatusCode);
        using var reshare = await recipient.PostAsJsonAsync(share, new[] { OwnerId(other) });
        Assert.Equal(HttpStatusCode.NotFound, reshare.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await recipient.DeleteAsync($"{share}/{recipientId}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await recipient.PostAsync($"{path}/public-link", null)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await recipient.DeleteAsync($"{path}/public-link")).StatusCode);

        Assert.Equal(HttpStatusCode.NoContent, (await owner.DeleteAsync($"{share}/{recipientId}")).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await owner.DeleteAsync($"{share}/{recipientId}")).StatusCode);
        Assert.Empty(await recipient.GetFromJsonAsync<JsonElement[]>($"{Url}/shared") ?? []);
        Assert.Equal(HttpStatusCode.NotFound, (await recipient.GetAsync(path)).StatusCode);
        await this.CheckAuditAsync(id, OwnerId(owner), recipientId, "Shared", "Unshared");
    }

    [Fact]
    public async Task InvalidRecipientRejectsEntireBatch()
    {
        using var owner = await this.SignedInAsync();
        using var recipient = await this.SignedInAsync();
        using var inactive = await this.SignedInAsync();
        using var admin = await this.SignedInAsync(admin: true);
        using var suspend = new HttpRequestMessage(HttpMethod.Patch, $"/admin/users/{OwnerId(inactive)}/status");
        suspend.Headers.Authorization = admin.DefaultRequestHeaders.Authorization;
        suspend.Content = JsonContent.Create(new { status = "Suspended" });
        (await fixture.Client.SendAsync(suspend)).EnsureSuccessStatusCode();

        var id = await CreateAsync(owner, 3m, "2022-06-01T12:00:00Z");
        var path = $"{Url}/{id}/share";
        foreach (var invalid in new[] { OwnerId(owner), Guid.NewGuid(), OwnerId(inactive), Guid.Empty })
        {
            using var result = await owner.PostAsJsonAsync(path, new[] { OwnerId(recipient), invalid });
            Assert.Equal(HttpStatusCode.BadRequest, result.StatusCode);
        }

        await using var offline = fixture.StartJourneys(fixture.Client.BaseAddress!)
            .WithWebHostBuilder(builder => builder.ConfigureServices(services =>
                services.AddSingleton<IRecipientValidator, OfflineRecipients>()));
        using var client = offline.CreateClient();
        client.DefaultRequestHeaders.Authorization = owner.DefaultRequestHeaders.Authorization;
        using var unavailable = await client.PostAsJsonAsync(path, new[] { OwnerId(recipient) });
        Assert.Equal(HttpStatusCode.ServiceUnavailable, unavailable.StatusCode);
        Assert.Empty(await recipient.GetFromJsonAsync<JsonElement[]>($"{Url}/shared") ?? []);
        await this.CheckAuditAsync(id, OwnerId(owner), null);
    }

    [Fact]
    public async Task ConcurrentLinksLeaveOneActive()
    {
        using var owner = await this.SignedInAsync();
        var id = await CreateAsync(owner, 12m, "2022-06-01T12:00:00Z");
        var path = $"{Url}/{id}/public-link";
        Assert.Equal(HttpStatusCode.Unauthorized, (await fixture.JourneyClient.PostAsync(path, null)).StatusCode);
        await using var gateway = new WebApplicationFactory<Gateway.Program>().WithWebHostBuilder(builder =>
            builder.UseSetting("ReverseProxy:Clusters:journeys:Destinations:primary:Address", fixture.JourneyClient.BaseAddress!.AbsoluteUri));
        using var anonymous = gateway.CreateClient();
        await ExpectPublicAsync(anonymous, "/api/public/journeys/unknown", HttpStatusCode.NotFound);
        var links = await Task.WhenAll(CreateLinkAsync(owner, path), CreateLinkAsync(owner, path));
        using var first = await anonymous.GetAsync(links[0].AbsolutePath);
        var active = first.IsSuccessStatusCode ? links[0] : links[1];
        var previous = first.IsSuccessStatusCode ? links[1] : links[0];
        await ExpectPublicAsync(anonymous, previous.AbsolutePath, HttpStatusCode.Gone);
        await ExpectPublicAsync(anonymous, active.AbsolutePath, HttpStatusCode.OK);
        await this.CheckStoredHashAsync(id, active);
        Assert.Equal(HttpStatusCode.NoContent, (await owner.DeleteAsync(path)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await owner.DeleteAsync(path)).StatusCode);
        await ExpectPublicAsync(anonymous, active.AbsolutePath, HttpStatusCode.Gone);
        await this.CheckAuditAsync(id, OwnerId(owner), null, "LinkCreated", "LinkCreated", "LinkRevoked", "LinkRevoked");
    }

    [Fact]
    public async Task FailedReplacementKeepsOldLink()
    {
        using var owner = await this.SignedInAsync();
        var id = await CreateAsync(owner, 12m, "2022-06-01T12:00:00Z");
        var path = $"{Url}/{id}/public-link";
        var original = await CreateLinkAsync(owner, path);

        // Allow revoking the current link, then fail the replacement insert for this journey only.
        await using var connection = new NpgsqlConnection(fixture.JourneyConnection);
        await connection.OpenAsync();
        var sql = $"""
            ALTER TABLE "PublicLinks" ADD CONSTRAINT "reject_{id:N}"
            CHECK ("JourneyId" <> '{id:D}'::uuid OR "RevokedAt" IS NOT NULL) NOT VALID
            """;
        await using var command = new NpgsqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync();
        using var failed = await owner.PostAsync(path, null);
        Assert.Equal(HttpStatusCode.InternalServerError, failed.StatusCode);
        await ExpectPublicAsync(fixture.JourneyClient, original.AbsolutePath, HttpStatusCode.OK);
        await this.CheckAuditAsync(id, OwnerId(owner), null, "LinkCreated");
    }

    [Fact]
    public async Task DeletionRevokesSharedAccess()
    {
        using var owner = await this.SignedInAsync();
        using var recipient = await this.SignedInAsync();
        using var second = await this.SignedInAsync();
        var id = await CreateAsync(owner, 12m, "2022-06-01T12:00:00Z");
        var path = $"{Url}/{id}";
        var ids = new[] { OwnerId(recipient), OwnerId(second) };
        (await owner.PostAsJsonAsync($"{path}/share", ids)).EnsureSuccessStatusCode();
        var link = await CreateLinkAsync(owner, $"{path}/public-link");
        await ExpectPublicAsync(fixture.JourneyClient, link.AbsolutePath, HttpStatusCode.OK);
        Assert.Equal(HttpStatusCode.OK, (await recipient.GetAsync(path)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await second.GetAsync(path)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await owner.DeleteAsync(path)).StatusCode);
        await ExpectPublicAsync(fixture.JourneyClient, link.AbsolutePath, HttpStatusCode.Gone);
        Assert.Equal(HttpStatusCode.NotFound, (await recipient.GetAsync(path)).StatusCode);
        Assert.Empty(await second.GetFromJsonAsync<JsonElement[]>($"{Url}/shared") ?? []);
        Assert.Equal(HttpStatusCode.NotFound, (await owner.PostAsync($"{path}/public-link", null)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await owner.PostAsJsonAsync($"{path}/share", ids)).StatusCode);
        await this.CheckAuditAsync(id, OwnerId(owner), null, "LinkCreated", "LinkRevoked", "Shared", "Shared", "Unshared", "Unshared");
    }

    private static async Task<Uri> CreateLinkAsync(HttpClient owner, string path)
    {
        using var result = await owner.PostAsync(path, null);
        Assert.Equal(HttpStatusCode.Created, result.StatusCode);
        Assert.True(result.Headers.CacheControl?.NoStore);
        var link = new Uri((await result.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("url").GetString()!);
        Assert.Equal("https://public.example", link.GetLeftPart(UriPartial.Authority));
        Assert.Equal(43, link.Segments.Last().Length);
        return link;
    }

    private static async Task ExpectPublicAsync(HttpClient client, string path, HttpStatusCode status)
    {
        using var response = await client.GetAsync(path);
        Assert.Equal(status, response.StatusCode);
        Assert.True(response.Headers.CacheControl?.NoStore);
        if (status == HttpStatusCode.OK)
        {
            var journey = await response.Content.ReadFromJsonAsync<JsonElement>();
            Assert.Equal("Tirana", journey.GetProperty("startLocation").GetString());
            Assert.False(journey.TryGetProperty("userId", out _));
            Assert.False(journey.TryGetProperty("id", out _));
        }
    }

    private async Task CheckStoredHashAsync(Guid id, Uri link)
    {
        await using var connection = new NpgsqlConnection(fixture.JourneyConnection);
        await connection.OpenAsync();
        const string sql = """
            SELECT "TokenHash" FROM "PublicLinks" WHERE "JourneyId" = @id AND "RevokedAt" IS NULL
            """;
        await using var command = new NpgsqlCommand(sql, connection);
        command.Parameters.AddWithValue("id", id);
        var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(link.Segments.Last())));
        await using var reader = await command.ExecuteReaderAsync();
        Assert.True(await reader.ReadAsync());
        Assert.True(hash == reader.GetString(0), "Only the SHA-256 hash should be persisted.");
        Assert.False(await reader.ReadAsync());
    }

    private async Task CheckAuditAsync(Guid id, Guid actor, Guid? recipient, params string[] expected)
    {
        await using var connection = new NpgsqlConnection(fixture.JourneyConnection);
        await connection.OpenAsync();
        const string sql = """
            SELECT "Action", "ActorId", "RecipientUserId" FROM "ShareAudits" WHERE "JourneyId" = @id ORDER BY "Action"
            """;
        await using var command = new NpgsqlCommand(sql, connection);
        command.Parameters.AddWithValue("id", id);
        await using var reader = await command.ExecuteReaderAsync();
        foreach (var action in expected)
        {
            Assert.True(await reader.ReadAsync());
            Assert.Equal(action, reader.GetString(0));
            Assert.Equal(actor, reader.GetGuid(1));
            if (recipient.HasValue)
            {
                Assert.Equal(recipient, reader.GetGuid(2));
            }
            else if (action.StartsWith("Link", StringComparison.Ordinal))
            {
                Assert.True(reader.IsDBNull(2));
            }
        }

        Assert.False(await reader.ReadAsync());
    }

    private sealed class OfflineRecipients : IRecipientValidator
    {
        public Task<bool?> AreAllUsersActiveAsync(Guid[] userIds, CancellationToken cancellationToken) =>
            Task.FromResult<bool?>(null);
    }
}
