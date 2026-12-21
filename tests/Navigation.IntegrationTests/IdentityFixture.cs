using System.Buffers.Text;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Npgsql;
using Testcontainers.PostgreSql;
using Xunit;

namespace Navigation.IntegrationTests;

public sealed class IdentityFixture : IAsyncLifetime
{
    private readonly PostgreSqlContainer postgres = new PostgreSqlBuilder("postgres:17-alpine")
        .WithPassword(Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)))
        .Build();

    private WebApplicationFactory<Identity.Api.Program> factory = null!;
    private WebApplicationFactory<Journeys.Api.Program> journeys = null!;
    private string publicKey = string.Empty;

    public HttpClient Client { get; private set; } = null!;

    public HttpClient JourneyClient { get; private set; } = null!;

    public string JourneyConnection => new NpgsqlConnectionStringBuilder(this.ConnectionString)
    {
        Database = "journey_db",
    }.ConnectionString;

    public string AdminEmail { get; } = "admin@tests.invalid";

    public string Password { get; } = Guid.NewGuid().ToString("N") + "Aa1!";

    public string ServiceKey { get; } = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));

    public string ConnectionString => this.postgres.GetConnectionString();

    public string RewardsConnection => new NpgsqlConnectionStringBuilder(this.ConnectionString)
    {
        Database = "rewards_db",
    }.ConnectionString;

    internal Action<IWebHostBuilder> ConfigureBroker { get; init; } =
        builder => builder.UseSetting("RabbitMQ:Enabled", "false");

    public async Task InitializeAsync()
    {
        await this.postgres.StartAsync();
        await using var connection = new NpgsqlConnection(this.ConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand("CREATE DATABASE journey_db", connection);
        await command.ExecuteNonQueryAsync();
        command.CommandText = "CREATE DATABASE rewards_db";
        await command.ExecuteNonQueryAsync();
        using var rsa = RSA.Create(2048);
        var parameters = rsa.ExportParameters(false);
        this.publicKey = JsonSerializer.Serialize(new
        {
            kty = "RSA",
            n = Base64Url.EncodeToString(parameters.Modulus!),
            e = Base64Url.EncodeToString(parameters.Exponent!),
        });

        var signingKey = Convert.ToBase64String(rsa.ExportPkcs8PrivateKey());
        this.factory = new WebApplicationFactory<Identity.Api.Program>()
            .WithWebHostBuilder(builder =>
            {
                builder.UseUrls("http://127.0.0.1:0");
                builder.UseSetting("ConnectionStrings:Identity", this.ConnectionString);
                this.ConfigureBroker(builder);
                builder.UseSetting("Identity:AdminEmail", this.AdminEmail);
                builder.UseSetting("Identity:AdminPassword", this.Password);
                builder.UseSetting("Identity:SigningKey", signingKey);
                builder.UseSetting("Identity:ServiceKey", this.ServiceKey);
                builder.UseSetting("Logging:LogLevel:Default", "Warning");
                builder.UseSetting("Logging:EventLog:LogLevel:Default", "None");
            });
        this.factory.UseKestrel(0);
        this.Client = this.factory.CreateClient();
        this.journeys = this.StartJourneys(this.Client.BaseAddress!);
        this.journeys.UseKestrel(0);
        this.JourneyClient = this.journeys.CreateClient();
    }

    public WebApplicationFactory<Journeys.Api.Program> StartJourneys(Uri identityAddress) =>
        new WebApplicationFactory<Journeys.Api.Program>().WithWebHostBuilder(builder =>
        {
            builder.UseUrls("http://127.0.0.1:0");
            builder.UseSetting("ConnectionStrings:Journeys", this.JourneyConnection);
            this.ConfigureBroker(builder);
            builder.UseSetting("Identity:Address", identityAddress.AbsoluteUri);
            builder.UseSetting("PublicLinks:BaseUrl", "https://public.example");
            builder.UseSetting("Identity:PublicKey", this.publicKey);
            builder.UseSetting("Identity:ServiceKey", this.ServiceKey);
            builder.UseSetting("Logging:LogLevel:Default", "Warning");
            builder.UseSetting("Logging:EventLog:LogLevel:Default", "None");
        });

    public WebApplicationFactory<Rewards.Worker.Program> StartRewards() =>
        new WebApplicationFactory<Rewards.Worker.Program>().WithWebHostBuilder(builder =>
        {
            builder.UseSetting("ConnectionStrings:Rewards", this.RewardsConnection);
            this.ConfigureBroker(builder);
            builder.UseSetting("Logging:LogLevel:Default", "Warning");
            builder.UseSetting("Logging:EventLog:LogLevel:Default", "None");
        });

    public async Task DisposeAsync()
    {
        this.JourneyClient?.Dispose();
        if (this.journeys is not null)
        {
            await this.journeys.DisposeAsync();
        }

        this.Client?.Dispose();
        if (this.factory is not null)
        {
            await this.factory.DisposeAsync();
        }

        await this.postgres.DisposeAsync();
    }
}
