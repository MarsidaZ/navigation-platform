using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Navigation.Identity.Application;
using Navigation.Identity.Infrastructure;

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
        builder.Services.AddProblemDetails();
        builder.Services.AddExceptionHandler<AccountExceptionHandler>();
        builder.Services.AddSingleton(TimeProvider.System);
        builder.Services.AddSingleton<CredentialsValidator>();
        builder.Services.AddMediatR(config => config.RegisterServicesFromAssemblyContaining<AccountHandlers>());
        builder.Services.AddIdentityStorage(Required("ConnectionStrings:Identity"));
        builder.Services.AddSessionAuthentication(Required("Identity:SigningKey"));
        builder.Services.AddSingleton(new ServiceKeyFilter(Required("Identity:ServiceKey")));
        builder.Services.AddHealthChecks().AddCheck<DatabaseReadiness>("identity-db");

        var app = builder.Build();
        await app.Services.InitializeIdentityAsync(Required("Identity:AdminEmail"), Required("Identity:AdminPassword"));

        app.UseExceptionHandler();
        app.UseStatusCodePages();
        app.UseAuthentication();
        app.UseAuthorization();
        app.MapControllers();
        app.MapHealthChecks("/healthz", new HealthCheckOptions { Predicate = _ => false });
        app.MapHealthChecks("/readyz");
        await app.RunAsync();
    }
}
