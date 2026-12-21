using System.Globalization;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;

namespace Navigation.Messaging;

internal sealed class RabbitWorker<TDatabase>(
    IServiceScopeFactory scopeFactory,
    ILogger<RabbitWorker<TDatabase>> logger,
    ConnectionFactory factory,
    string? queue) : BackgroundService
    where TDatabase : DbContext
{
    private const int MaxDeliveryAttempts = 3;

    private volatile bool connected;

    public bool IsConnected => this.connected;

    public static void Register(IServiceCollection services, IConfiguration configuration, string? queue = null)
    {
        var section = configuration.GetSection("RabbitMQ");
        if (string.Equals(section["Enabled"], "false", StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        string Required(string key) => !string.IsNullOrWhiteSpace(section[key])
            ? section[key]!
            : throw new InvalidOperationException($"Missing RabbitMQ setting {key}.");

        var factory = new ConnectionFactory
        {
            HostName = Required("Host"),
            Port = int.Parse(section["Port"] ?? "5672", CultureInfo.InvariantCulture),
            UserName = Required("Username"),
            Password = Required("Password"),
            AutomaticRecoveryEnabled = false,
            RequestedConnectionTimeout = TimeSpan.FromSeconds(5),
            ContinuationTimeout = TimeSpan.FromSeconds(5),
            RequestedHeartbeat = TimeSpan.FromSeconds(10),
        };
        services.AddSingleton(provider => new RabbitWorker<TDatabase>(
            provider.GetRequiredService<IServiceScopeFactory>(),
            provider.GetRequiredService<ILogger<RabbitWorker<TDatabase>>>(),
            factory,
            queue));
        services.AddHostedService(provider => provider.GetRequiredService<RabbitWorker<TDatabase>>());
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var reconnectDelaySeconds = 1;
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await this.RunConnectionAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception error)
            {
                BrokerLog.Disconnected(logger, error.GetType().Name);
            }
            finally
            {
                if (this.connected)
                {
                    reconnectDelaySeconds = 1;
                }

                this.connected = false;
            }

            await Task.Delay(TimeSpan.FromSeconds(reconnectDelaySeconds), stoppingToken);
            reconnectDelaySeconds = Math.Min(reconnectDelaySeconds * 2, 30);
        }
    }

    private async Task RunConnectionAsync(CancellationToken cancellationToken)
    {
        await using var connection = await factory.CreateConnectionAsync(cancellationToken);
        var options = new CreateChannelOptions(publisherConfirmationsEnabled: true, publisherConfirmationTrackingEnabled: true);
        await using var publisher = await connection.CreateChannelAsync(options, cancellationToken);
        await BrokerTopology.DeclareAsync(publisher, cancellationToken);

        await using var subscriber = queue is null ? null : await connection.CreateChannelAsync(cancellationToken: cancellationToken);
        var subscriptionEnded = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        if (subscriber is not null)
        {
            await subscriber.BasicQosAsync(0, 1, false, cancellationToken);
            var consumer = new AsyncEventingBasicConsumer(subscriber);
            consumer.ReceivedAsync += (_, message) => this.HandleDeliveryAsync(subscriber, message, cancellationToken);
            consumer.UnregisteredAsync += (_, _) => EndSubscription();
            subscriber.CallbackExceptionAsync += (_, _) => EndSubscription();
            await subscriber.BasicConsumeAsync(queue!, false, consumer, cancellationToken);
        }

        this.connected = true;
        BrokerLog.Connected(logger);
        while (publisher.IsOpen && subscriber?.IsOpen != false && !subscriptionEnded.Task.IsCompleted)
        {
            cancellationToken.ThrowIfCancellationRequested();
            await using var scope = scopeFactory.CreateAsyncScope();
            var database = scope.ServiceProvider.GetRequiredService<TDatabase>();
            if (!await OutboxPublisher.TryPublishNextAsync(database, publisher, logger, cancellationToken))
            {
                await Task.Delay(TimeSpan.FromMilliseconds(500), cancellationToken);
            }
        }

        Task EndSubscription()
        {
            subscriptionEnded.TrySetResult();
            return Task.CompletedTask;
        }
    }

    private async Task HandleDeliveryAsync(
        IChannel channel, BasicDeliverEventArgs message, CancellationToken cancellationToken)
    {
        var suppliedCorrelationId = message.BasicProperties.CorrelationId;
        var correlationId = suppliedCorrelationId is { Length: > 0 and <= 64 } &&
            suppliedCorrelationId.All(character => char.IsAsciiLetterOrDigit(character) || character is '-' or '_')
            ? suppliedCorrelationId
            : "unavailable";
        var messageId = Guid.TryParse(message.BasicProperties.MessageId, out var parsedMessageId)
            ? parsedMessageId
            : Guid.Empty;

        for (var attempt = 1; attempt <= MaxDeliveryAttempts; attempt++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                await using var scope = scopeFactory.CreateAsyncScope();
                var consumer = scope.ServiceProvider.GetRequiredService<IEventConsumer>();
                await consumer.HandleAsync(message.RoutingKey, message.Body, cancellationToken);
            }
            catch (Exception error) when (!cancellationToken.IsCancellationRequested)
            {
                var shouldDeadLetter = attempt == MaxDeliveryAttempts ||
                    error is JsonException or InvalidDataException;
                BrokerLog.DeliveryFailed(logger, queue!, attempt, shouldDeadLetter, error.GetType().Name, correlationId);
                if (shouldDeadLetter)
                {
                    await channel.BasicNackAsync(message.DeliveryTag, false, requeue: false, cancellationToken);
                    return;
                }

                await Task.Delay(TimeSpan.FromMilliseconds(200 * attempt), cancellationToken);
                continue;
            }

            // A failed acknowledgement must not reject work that the database already committed.
            await channel.BasicAckAsync(message.DeliveryTag, false, cancellationToken);
            BrokerLog.Acknowledged(logger, messageId, queue!, correlationId);
            return;
        }
    }
}
