using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Navigation.Contracts;
using Npgsql;
using RabbitMQ.Client;
using Xunit;
using static Navigation.IntegrationTests.MessagingFixture;

namespace Navigation.IntegrationTests;

public sealed class MessagingTests(MessagingFixture fixture) : IClassFixture<MessagingFixture>
{
    private const string Exchange = "navigation.events";
    private const string DailyTotalSql = """SELECT "TotalDistanceKm" FROM "DailyTotals" WHERE "UserId" = @id""";
    private const string RewardCountSql = """SELECT COUNT(*) FROM "DailyRewards" WHERE "UserId" = @id""";

    [Fact]
    public async Task ConcurrentWorkersAwardOnce()
    {
        var (userId, token) = await this.SignInAsync();
        using var client = new HttpClient { BaseAddress = fixture.Hosts.JourneyClient.BaseAddress };
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        var firstJourneyId = await CreateJourneyAsync(client, 18m);
        await this.WaitForTotalAsync(userId, 18m);
        var concurrentJourneyIds = await Task.WhenAll(
            CreateJourneyAsync(client, 3m), CreateJourneyAsync(client, 3m));
        await this.WaitForTotalAsync(userId, 24m);

        const string triggerJourneySql = """
            SELECT r."TriggerJourneyId" FROM "DailyRewards" r
            JOIN "OutboxMessages" o ON o."Payload"->'Payload'->>'TriggerJourneyId' = r."TriggerJourneyId"::text
            WHERE r."UserId" = @id AND r."CalendarDate" = DATE '2025-01-02' AND o."PublishedAt" IS NOT NULL
            """;
        await EventuallyAsync(async () => await this.QueryRewardsScalarAsync(triggerJourneySql, userId) is Guid);
        var triggerJourneyId = Assert.IsType<Guid>(await this.QueryRewardsScalarAsync(triggerJourneySql, userId));
        Assert.Contains(triggerJourneyId, concurrentJourneyIds);
        await EventuallyAsync(() => IsDailyGoalAchievedAsync(client, triggerJourneyId));
        Assert.False(await IsDailyGoalAchievedAsync(client, firstJourneyId));
        Assert.False(await IsDailyGoalAchievedAsync(client, concurrentJourneyIds.Single(id => id != triggerJourneyId)));
        Assert.Equal(1L, await this.QueryRewardsScalarAsync(RewardCountSql, userId));
        const string outboxCountSql = """
            SELECT COUNT(*) FROM "OutboxMessages" WHERE "Type" = 'DailyGoalAchieved'
            AND "Payload"->'Payload'->>'UserId' = @id::text
            """;
        Assert.Equal(1L, await this.QueryRewardsScalarAsync(outboxCountSql, userId));

        (await client.DeleteAsync($"/api/journeys/{triggerJourneyId}")).EnsureSuccessStatusCode();
        await this.WaitForTotalAsync(userId, 21m);
        (await client.DeleteAsync($"/api/journeys/{firstJourneyId}")).EnsureSuccessStatusCode();
        await this.WaitForTotalAsync(userId, 3m);
        var laterJourneyId = await CreateJourneyAsync(client, 19m);
        await this.WaitForTotalAsync(userId, 22m);
        Assert.False(await IsDailyGoalAchievedAsync(client, laterJourneyId));
        Assert.Equal(triggerJourneyId, await this.QueryRewardsScalarAsync(triggerJourneySql, userId));
        Assert.Equal(1L, await this.QueryRewardsScalarAsync(outboxCountSql, userId));
    }

    [Fact]
    public async Task IgnoresDuplicateAndLateEvents()
    {
        var userId = Guid.NewGuid();
        var date = new DateOnly(2025, 1, 2);
        var journeyId = Guid.NewGuid();
        var original = CreateEnvelope(new JourneyCreated(journeyId, userId, date, 7m));
        await this.PublishAsync(original);
        await this.PublishAsync(original);
        await this.PublishAsync(CreateEnvelope(original.Payload));
        await this.WaitForTotalAsync(userId, 7m);
        var deleted = CreateEnvelope(new JourneyDeleted(journeyId, userId, date, 7m));
        await this.PublishAsync(deleted);
        await this.PublishAsync(deleted);
        await this.PublishAsync(CreateEnvelope(deleted.Payload));
        await this.WaitForTotalAsync(userId, 0m);

        var lateJourneyId = Guid.NewGuid();
        var tombstone = CreateEnvelope(new JourneyDeleted(lateJourneyId, userId, date, 21m));
        await this.PublishAsync(tombstone);
        await this.WaitForClaimAsync(tombstone.EventId);
        var lateCreation = CreateEnvelope(new JourneyCreated(lateJourneyId, userId, date, 21m));
        await this.PublishAsync(lateCreation);
        await this.WaitForClaimAsync(lateCreation.EventId);
        const string isDeletedSql = """SELECT "IsDeleted" FROM "JourneyProjections" WHERE "JourneyId" = @id""";
        Assert.Equal(true, await this.QueryRewardsScalarAsync(isDeletedSql, lateJourneyId));
        Assert.Equal(0m, await this.QueryRewardsScalarAsync(DailyTotalSql, userId));
        Assert.Equal(0L, await this.QueryRewardsScalarAsync(RewardCountSql, userId));
    }

    [Fact]
    public async Task RetriesFailedProjectionWrites()
    {
        var userId = Guid.NewGuid();
        var journeyId = Guid.NewGuid();
        var message = CreateEnvelope(new JourneyCreated(journeyId, userId, new DateOnly(2025, 1, 2), 5m));
        await using var db = new NpgsqlConnection(fixture.Hosts.RewardsConnection);
        await db.OpenAsync();

        // Sequence increments survive rollback. Only this projection's first insert fails.
        var sql = $"""
            CREATE SEQUENCE retry_{journeyId:N};
            ALTER TABLE "JourneyProjections" ADD CONSTRAINT "retry_{journeyId:N}"
            CHECK (CASE WHEN "JourneyId" = '{journeyId:D}'::uuid THEN nextval('retry_{journeyId:N}') > 1 ELSE true END)
            """;
        await using var command = new NpgsqlCommand(sql, db);
        await command.ExecuteNonQueryAsync();
        await this.PublishAsync(message);
        await this.WaitForClaimAsync(message.EventId);
        await this.WaitForTotalAsync(userId, 5m);
        command.CommandText = $"SELECT last_value FROM retry_{journeyId:N}";
        Assert.Equal(2L, await command.ExecuteScalarAsync());
    }

    [Fact]
    public async Task DeadLettersUnsupportedVersions()
    {
        var userId = Guid.NewGuid();
        var journey = new JourneyCreated(Guid.NewGuid(), userId, new DateOnly(2025, 1, 2), 8m);
        var message = CreateEnvelope(journey) with { Version = 99 };
        await this.PublishAsync(message);
        await EventuallyAsync(async () => (await fixture.Channel.QueueDeclarePassiveAsync("navigation.dead")).MessageCount > 0);
        var deadLetter = await fixture.Channel.BasicGetAsync("navigation.dead", true);
        Assert.NotNull(deadLetter);
        Assert.Equal(message.EventId.ToString(), deadLetter.BasicProperties.MessageId);
        Assert.Null(await this.QueryRewardsScalarAsync(DailyTotalSql, userId));
    }

    [Fact]
    public async Task OutboxRetryPreservesEventId()
    {
        const string queue = "identity.status.inspection";
        var (userId, _) = await this.SignInAsync();
        var (_, adminToken) = await this.SignInAsync(admin: true);
        await fixture.Channel.QueueUnbindAsync(queue, Exchange, nameof(UserStatusChanged));
        using var request = new HttpRequestMessage(HttpMethod.Patch, $"/admin/users/{userId}/status");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);
        request.Content = JsonContent.Create(new { status = "Suspended" });
        using var response = await fixture.Hosts.Client.SendAsync(request);
        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        await EventuallyAsync(async () => (await fixture.Channel.QueueDeclarePassiveAsync(queue)).MessageCount > 0);
        var result = await fixture.Channel.BasicGetAsync(queue, true);
        Assert.NotNull(result);
        Assert.True(result.BasicProperties.Persistent);
        var envelope = JsonSerializer.Deserialize<EventEnvelope<UserStatusChanged>>(result.Body.Span)!;
        Assert.Equal(userId, envelope.Payload.UserId);
        Assert.Equal(envelope.EventId.ToString(), result.BasicProperties.MessageId);

        await using var connection = new NpgsqlConnection(fixture.Hosts.ConnectionString);
        await connection.OpenAsync();
        const string sql = """
            SELECT "Attempts" FROM "OutboxMessages" WHERE "EventId" = @id AND "PublishedAt" IS NOT NULL
            """;
        await using var command = new NpgsqlCommand(sql, connection);
        command.Parameters.AddWithValue("id", envelope.EventId);
        await EventuallyAsync(async () => await command.ExecuteScalarAsync() is int attempts && attempts > 0);
    }

    private static EventEnvelope<T> CreateEnvelope<T>(T payload) =>
        new(Guid.NewGuid(), typeof(T).Name, 1, DateTimeOffset.UtcNow, "test-trace", payload);

    private static async Task<Guid> CreateJourneyAsync(HttpClient client, decimal distanceKm)
    {
        var input = new
        {
            startLocation = "Tirana",
            arrivalLocation = "Durres",
            startTime = "2025-01-02T09:00:00Z",
            arrivalTime = "2025-01-02T10:00:00Z",
            transportationType = "Train",
            distanceKm,
        };
        using var response = await client.PostAsJsonAsync("/api/journeys", input);
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
    }

    private static async Task<bool> IsDailyGoalAchievedAsync(HttpClient client, Guid journeyId)
    {
        var journey = await client.GetFromJsonAsync<JsonElement>($"/api/journeys/{journeyId}");
        return journey.GetProperty("isDailyGoalAchieved").GetBoolean();
    }

    private async Task<(Guid UserId, string Token)> SignInAsync(bool admin = false)
    {
        var email = admin ? fixture.Hosts.AdminEmail : $"{Guid.NewGuid():N}@tests.invalid";
        var credentials = new { email, password = fixture.Hosts.Password };
        var userId = Guid.Empty;
        if (!admin)
        {
            using var registration = await fixture.Hosts.Client.PostAsJsonAsync("/api/auth/register", credentials);
            registration.EnsureSuccessStatusCode();
            userId = (await registration.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("userId").GetGuid();
        }

        using var login = await fixture.Hosts.Client.PostAsJsonAsync("/api/auth/login", credentials);
        login.EnsureSuccessStatusCode();
        return (userId, (await login.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("accessToken").GetString()!);
    }

    private async Task PublishAsync<T>(EventEnvelope<T> message)
    {
        var properties = new BasicProperties { Persistent = true, MessageId = message.EventId.ToString() };
        await fixture.Channel.BasicPublishAsync(Exchange, message.Type, true, properties, JsonSerializer.SerializeToUtf8Bytes(message));
    }

    private Task WaitForTotalAsync(Guid userId, decimal expected) =>
        EventuallyAsync(async () =>
            await this.QueryRewardsScalarAsync(DailyTotalSql, userId) is decimal total && total == expected);

    private Task WaitForClaimAsync(Guid eventId) =>
        EventuallyAsync(async () => await this.QueryRewardsScalarAsync(
            """SELECT "EventId" FROM "ProcessedEvents" WHERE "EventId" = @id""", eventId) is Guid);

    private async Task<object?> QueryRewardsScalarAsync(string sql, Guid id)
    {
        await using var db = new NpgsqlConnection(fixture.Hosts.RewardsConnection);
        await db.OpenAsync();
        await using var command = new NpgsqlCommand(sql, db);
        command.Parameters.AddWithValue("id", id);
        return await command.ExecuteScalarAsync();
    }
}
