using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using RabbitMQ.Client;
using Testcontainers.RabbitMq;
using Xunit;

namespace Navigation.IntegrationTests;

public sealed class MessagingFixture : IAsyncLifetime
{
    private readonly string password = Guid.NewGuid().ToString("N");
    private readonly RabbitMqContainer broker;
    private readonly List<WebApplicationFactory<Rewards.Worker.Program>> workers = [];
    private IConnection? connection;

    public MessagingFixture()
    {
        this.broker = new RabbitMqBuilder("rabbitmq:4-management-alpine")
            .WithUsername("navigation")
            .WithPassword(this.password)
            .Build();
        this.Hosts = new IdentityFixture { ConfigureBroker = this.ConfigureBroker };
    }

    public IdentityFixture Hosts { get; }

    public IChannel Channel { get; private set; } = null!;

    public HttpClient CreateWorkerClient() => this.workers[0].CreateClient();

    public async Task InitializeAsync()
    {
        await this.broker.StartAsync();
        await this.Hosts.InitializeAsync();
        var factory = new ConnectionFactory
        {
            HostName = this.broker.Hostname,
            Port = this.broker.GetMappedPublicPort(5672),
            UserName = "navigation",
            Password = this.password,
        };
        this.connection = await factory.CreateConnectionAsync();
        this.Channel = await this.connection.CreateChannelAsync(new CreateChannelOptions(true, true));
        await this.StartWorkersAsync();
        await EventuallyAsync(async () => (await this.Channel.QueueDeclarePassiveAsync("rewards.journeys")).ConsumerCount == 2);
    }

    public async Task StartWorkersAsync()
    {
        for (var i = 0; i < 2; i++)
        {
            var worker = this.Hosts.StartRewards();
            this.workers.Add(worker);
            using var client = worker.CreateClient();
            await EventuallyAsync(async () => (await client.GetAsync("/readyz")).IsSuccessStatusCode);
        }
    }

    public async Task SetBrokerRunningAsync(bool running)
    {
        var command = running ? "start_app" : "stop_app";
        var result = await this.broker.ExecAsync(["rabbitmqctl", command]);
        Assert.Equal(0, result.ExitCode);
    }

    public async Task StopWorkersAsync()
    {
        foreach (var worker in this.workers)
        {
            await worker.DisposeAsync();
        }

        this.workers.Clear();
    }

    public async Task DisposeAsync()
    {
        await this.StopWorkersAsync();
        await this.Hosts.DisposeAsync();
        if (this.Channel is not null)
        {
            await this.Channel.DisposeAsync();
        }

        if (this.connection is not null)
        {
            await this.connection.DisposeAsync();
        }

        await this.broker.DisposeAsync();
    }

    internal static async Task EventuallyAsync(Func<Task<bool>> condition)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(25));
        while (!await condition())
        {
            await Task.Delay(100, timeout.Token);
        }
    }

    private void ConfigureBroker(IWebHostBuilder builder)
    {
        builder.UseSetting("RabbitMQ:Host", this.broker.Hostname);
        builder.UseSetting("RabbitMQ:Port", this.broker.GetMappedPublicPort(5672).ToString(System.Globalization.CultureInfo.InvariantCulture));
        builder.UseSetting("RabbitMQ:Username", "navigation");
        builder.UseSetting("RabbitMQ:Password", this.password);
    }
}
