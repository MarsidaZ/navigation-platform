using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Navigation.Messaging;

namespace Navigation.Journeys.Infrastructure;

public static class JourneyServices
{
    public static bool IsBrokerReady(IServiceProvider services) =>
        services.GetService<RabbitWorker<JourneyDatabase>>()?.IsConnected ?? true;

    public static void AddJourneyMessaging(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddScoped<IEventConsumer, GoalConsumer>();
        RabbitWorker<JourneyDatabase>.Register(services, configuration, BrokerTopology.JourneysQueue);
    }
}
