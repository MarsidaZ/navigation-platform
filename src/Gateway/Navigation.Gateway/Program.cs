using Microsoft.AspNetCore.Diagnostics.HealthChecks;

namespace Navigation.Gateway;

public sealed class Program
{
    public static void Main(string[] args)
    {
        var builder = WebApplication.CreateBuilder(args);
        var proxy = builder.Configuration.GetRequiredSection("ReverseProxy");
        builder.Services.AddReverseProxy().LoadFromConfig(proxy);
        builder.Services.AddHttpClient("Readiness", client => client.Timeout = TimeSpan.FromSeconds(2));
        builder.Services.AddHealthChecks()
            .AddCheck<ApiReadinessCheck>("apis");

        var app = builder.Build();
        app.MapHealthChecks("/healthz", new HealthCheckOptions { Predicate = _ => false });
        app.MapHealthChecks("/readyz");
        app.MapReverseProxy();
        app.Run();
    }
}
