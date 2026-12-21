using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using Navigation.Journeys.Application;
using Navigation.Journeys.Infrastructure;
using Navigation.Observability;
using Navigation.Swagger;

namespace Navigation.Journeys.Api;

public sealed class Program
{
    public static async Task Main(string[] args)
    {
        var builder = WebApplication.CreateBuilder(args);

        string Required(string key) => !string.IsNullOrWhiteSpace(builder.Configuration[key])
            ? builder.Configuration[key]!
            : throw new InvalidOperationException($"Missing configuration: {key}.");

        builder.Services.AddControllers().AddJsonOptions(options =>
            options.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter()));
        builder.Services.AddExceptionHandler<JourneyExceptionHandler>();
        builder.AddObservability();
        builder.AddApiDocumentation("Journeys");
        builder.Services.AddSingleton(TimeProvider.System);
        builder.Services.AddSingleton<SearchJourneysValidator>();
        builder.Services.AddSingleton<MonthlyStatisticsValidator>();
        builder.Services.AddMediatR(config => config.RegisterServicesFromAssemblyContaining<JourneyHandlers>());
        var connection = Required("ConnectionStrings:Journeys");
        builder.Services.AddDbContext<JourneyDatabase>(options => options.UseNpgsql(connection));
        builder.Services.AddScoped<IJourneyStore, JourneyStore>();
        builder.Services.AddScoped<ISharingStore, SharingStore>();
        builder.Services.AddJourneyMessaging(builder.Configuration);
        builder.Services.AddTransient<IRecipientValidator>(services => services.GetRequiredService<IdentitySessionClient>());
        builder.Services.AddSingleton(new PublicLinkAddress(Required("PublicLinks:BaseUrl")));
        builder.Services.AddJourneyAuthentication(
            Required("Identity:Address"), Required("Identity:PublicKey"), Required("Identity:ServiceKey"));
        builder.Services.AddHttpClient("IdentityReadiness", client =>
        {
            client.BaseAddress = new Uri(Required("Identity:Address"));
            client.Timeout = TimeSpan.FromSeconds(2);
        }).ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = false });
        builder.Services.AddHealthChecks()
            .AddTypeActivatedCheck<BrokerReadiness>("rabbitmq", (Func<IServiceProvider, bool>)JourneyServices.IsBrokerReady)
            .AddCheck<DatabaseReadiness>("journey-db", timeout: TimeSpan.FromSeconds(2))
            .AddCheck<IdentityReadiness>("identity", timeout: TimeSpan.FromSeconds(2));

        var app = builder.Build();
        await using (var scope = app.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<JourneyDatabase>().Database.MigrateAsync();
        }

        app.UseObservability();
        app.UseApiDocumentation("journeys");
        app.UseAuthentication();
        app.UseAuthorization();
        app.MapControllers();
        await app.RunAsync();
    }
}
