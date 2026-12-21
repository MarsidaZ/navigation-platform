using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Navigation.Messaging;

namespace Navigation.Rewards.Infrastructure;

public static class RewardServices
{
    public static void AddRewards(this IServiceCollection services, IConfiguration configuration)
    {
        var connection = configuration["ConnectionStrings:Rewards"];
        if (string.IsNullOrWhiteSpace(connection))
        {
            throw new InvalidOperationException("Missing connection string for Rewards.");
        }

        services.AddDbContext<RewardDatabase>(options => options.UseNpgsql(connection));
        services.AddSingleton(TimeProvider.System);
        services.AddScoped<IEventConsumer, JourneyConsumer>();
        RabbitWorker<RewardDatabase>.Register(services, configuration, BrokerTopology.RewardsQueue);
    }

    public static bool IsBrokerReady(IServiceProvider services) =>
        services.GetService<RabbitWorker<RewardDatabase>>()?.IsConnected ?? true;
}
