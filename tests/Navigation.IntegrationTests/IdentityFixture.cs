using System.Security.Cryptography;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Testcontainers.PostgreSql;
using Xunit;

namespace Navigation.IntegrationTests;

public sealed class IdentityFixture : IAsyncLifetime
{
    private readonly PostgreSqlContainer postgres = new PostgreSqlBuilder("postgres:17-alpine")
        .WithPassword(Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)))
        .Build();

    private WebApplicationFactory<Identity.Api.Program> factory = null!;

    public HttpClient Client { get; private set; } = null!;

    public string AdminEmail { get; } = "admin@tests.invalid";

    public string Password { get; } = Guid.NewGuid().ToString("N") + "Aa1!";

    public string ServiceKey { get; } = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));

    public string ConnectionString => this.postgres.GetConnectionString();

    public async Task InitializeAsync()
    {
        await this.postgres.StartAsync();
        using var rsa = RSA.Create(2048);
        var signingKey = Convert.ToBase64String(rsa.ExportPkcs8PrivateKey());
        this.factory = new WebApplicationFactory<Identity.Api.Program>()
            .WithWebHostBuilder(builder =>
            {
                builder.UseSetting("ConnectionStrings:Identity", this.ConnectionString);
                builder.UseSetting("Identity:AdminEmail", this.AdminEmail);
                builder.UseSetting("Identity:AdminPassword", this.Password);
                builder.UseSetting("Identity:SigningKey", signingKey);
                builder.UseSetting("Identity:ServiceKey", this.ServiceKey);
                builder.UseSetting("Logging:LogLevel:Default", "Warning");
                builder.UseSetting("Logging:EventLog:LogLevel:Default", "None");
            });
        this.factory.UseKestrel(0);
        this.Client = this.factory.CreateClient();
    }

    public async Task DisposeAsync()
    {
        this.Client?.Dispose();
        if (this.factory is not null)
        {
            await this.factory.DisposeAsync();
        }

        await this.postgres.DisposeAsync();
    }
}
