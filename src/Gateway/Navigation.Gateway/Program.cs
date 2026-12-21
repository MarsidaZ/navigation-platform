using System.Threading.RateLimiting;
using Microsoft.AspNetCore.RateLimiting;
using Navigation.Observability;

namespace Navigation.Gateway;

public sealed class Program
{
    public static void Main(string[] args)
    {
        var builder = WebApplication.CreateBuilder(args);

        builder.AddObservability();
        var proxy = builder.Configuration.GetRequiredSection("ReverseProxy");
        builder.Services.AddReverseProxy().LoadFromConfig(proxy);
        builder.Services.AddRateLimiter(options =>
        {
            options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            options.AddPolicy("login", context => RateLimitPartition.GetFixedWindowLimiter(
                context.Connection.RemoteIpAddress?.MapToIPv6().ToString() ?? "unknown",
                _ => new FixedWindowRateLimiterOptions
                {
                    PermitLimit = 5,
                    Window = TimeSpan.FromMinutes(1),
                    QueueLimit = 0,
                }));
        });
        builder.Services.AddHttpClient("Readiness", client => client.Timeout = TimeSpan.FromSeconds(3))
            .ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = false });
        builder.Services.AddHealthChecks()
            .AddCheck<ApiReadinessCheck>("apis", timeout: TimeSpan.FromSeconds(4));

        var app = builder.Build();
        app.UseObservability();
        app.UseRouting();
        app.UseRateLimiter();
        app.MapGet("/swagger", () => Results.Redirect("/swagger/identity/index.html"));
        app.MapReverseProxy();
        app.Run();
    }
}
