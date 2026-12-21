using Navigation.Contracts;
using RabbitMQ.Client;

namespace Navigation.Messaging;

internal static class BrokerTopology
{
    public const string Exchange = "navigation.events";
    public const string RewardsQueue = "rewards.journeys";
    public const string JourneysQueue = "journeys.goals";
    private const string StatusQueue = "identity.status.inspection";
    private const string DeadLetters = "navigation.dead";

    public static async Task DeclareAsync(IChannel channel, CancellationToken cancellationToken)
    {
        await channel.ExchangeDeclareAsync(Exchange, ExchangeType.Topic, durable: true, cancellationToken: cancellationToken);
        await channel.ExchangeDeclareAsync(DeadLetters, ExchangeType.Fanout, durable: true, cancellationToken: cancellationToken);
        await channel.QueueDeclareAsync(DeadLetters, true, false, false, cancellationToken: cancellationToken);
        await channel.QueueBindAsync(DeadLetters, DeadLetters, string.Empty, cancellationToken: cancellationToken);

        var queueArguments = new Dictionary<string, object?> { ["x-dead-letter-exchange"] = DeadLetters };
        foreach (var queue in new[] { RewardsQueue, JourneysQueue, StatusQueue })
        {
            await channel.QueueDeclareAsync(queue, true, false, false, queueArguments, cancellationToken: cancellationToken);
        }

        await channel.QueueBindAsync(RewardsQueue, Exchange, nameof(JourneyCreated), cancellationToken: cancellationToken);
        await channel.QueueBindAsync(RewardsQueue, Exchange, nameof(JourneyDeleted), cancellationToken: cancellationToken);
        await channel.QueueBindAsync(JourneysQueue, Exchange, nameof(DailyGoalAchieved), cancellationToken: cancellationToken);
        await channel.QueueBindAsync(StatusQueue, Exchange, nameof(UserStatusChanged), cancellationToken: cancellationToken);
    }
}
