using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Serilog;
using Serilog.Events;

namespace Navigation.Observability;

internal static class Observability
{
    public static void AddObservability(this WebApplicationBuilder builder)
    {        
        builder.Logging.ClearProviders();
        builder.Services.AddSerilog(
            (_, logger) => logger
                .MinimumLevel.Information()
                .Filter.ByIncludingOnly(entry =>
                    entry.Properties.TryGetValue("SourceContext", out var source) &&
                    source is ScalarValue { Value: string category } &&
                    category.StartsWith("Navigation.", StringComparison.Ordinal))
                .Enrich.WithProperty("Service", builder.Environment.ApplicationName)
                .WriteTo.Console(new SafeJsonFormatter()),
            preserveStaticLogger: true);

        builder.Services.AddHttpContextAccessor();
        builder.Services.AddTransient<CorrelationHandler>();
        builder.Services.ConfigureHttpClientDefaults(client => client.AddHttpMessageHandler<CorrelationHandler>());
        builder.Services.AddProblemDetails(options => options.CustomizeProblemDetails = context =>
        {
            context.ProblemDetails.Extensions["correlationId"] = context.HttpContext.TraceIdentifier;
            context.ProblemDetails.Instance = null;
        });

        builder.Services.AddExceptionHandler<UnexpectedExceptionHandler>();
    }

    public static void UseObservability(this WebApplication app)
    {
        app.UseMiddleware<RequestDiagnostics>();
        app.UseExceptionHandler();
        app.UseStatusCodePages();
        app.MapHealthChecks("/healthz", new HealthCheckOptions { Predicate = _ => false });
        app.MapHealthChecks("/readyz");
    }
}
