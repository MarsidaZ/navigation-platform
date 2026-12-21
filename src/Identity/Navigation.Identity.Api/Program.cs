using Navigation.Identity.Application;
using Navigation.Identity.Infrastructure;
using Navigation.Observability;
using Navigation.Swagger;

namespace Navigation.Identity.Api;

public sealed class Program
{
    public static async Task Main(string[] args)
    {
        var builder = WebApplication.CreateBuilder(args);
        string Required(string key) => !string.IsNullOrWhiteSpace(builder.Configuration[key])
            ? builder.Configuration[key]!
            : throw new InvalidOperationException($"Missing configuration: {key}.");

        builder.Services.AddControllers();
        builder.AddApiDocumentation("Identity");
        builder.Services.AddExceptionHandler<AccountExceptionHandler>();
        builder.AddObservability();
        builder.Services.AddSingleton(TimeProvider.System);
        builder.Services.AddSingleton<CredentialsValidator>();
        builder.Services.AddMediatR(config => config.RegisterServicesFromAssemblyContaining<AccountHandlers>());
        builder.Services.AddIdentityStorage(Required("ConnectionStrings:Identity"));
        builder.Services.AddIdentityMessaging(builder.Configuration);
        builder.Services.AddSessionAuthentication(Required("Identity:SigningKey"));
        builder.Services.AddSingleton(new ServiceKeyFilter(Required("Identity:ServiceKey")));
        builder.Services.AddHealthChecks()
            .AddTypeActivatedCheck<BrokerReadiness>("rabbitmq", (Func<IServiceProvider, bool>)IdentityServices.IsBrokerReady)
            .AddCheck<DatabaseReadiness>("identity-db", timeout: TimeSpan.FromSeconds(2));

        var app = builder.Build();
        await app.Services.InitializeIdentityAsync(Required("Identity:AdminEmail"), Required("Identity:AdminPassword"));

        app.UseObservability();
        app.UseApiDocumentation("identity");
        app.UseAuthentication();
        app.UseAuthorization();
        app.MapControllers();
        await app.RunAsync();
    }
}
