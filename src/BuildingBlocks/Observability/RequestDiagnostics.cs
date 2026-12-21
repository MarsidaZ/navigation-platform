using System.Diagnostics;

namespace Navigation.Observability;

/// <summary>Tracks request outcomes using route templates, excluding request paths and bodies.</summary>
internal sealed partial class RequestDiagnostics(RequestDelegate next, ILogger<RequestDiagnostics> logger)
{
    public const string CorrelationIdHeader = "X-Correlation-ID";

    public async Task InvokeAsync(HttpContext context)
    {
        var suppliedCorrelationId = context.Request.Headers[CorrelationIdHeader].ToString();
        var correlationId = suppliedCorrelationId.Length is > 0 and <= 64 &&
            suppliedCorrelationId.All(character => char.IsAsciiLetterOrDigit(character) || character is '-' or '_')
            ? suppliedCorrelationId
            : Guid.NewGuid().ToString("N");

        context.TraceIdentifier = correlationId;
        context.Request.Headers[CorrelationIdHeader] = correlationId;
        context.Response.OnStarting(() =>
        {
            context.Response.Headers[CorrelationIdHeader] = correlationId;
            return Task.CompletedTask;
        });

        var start = Stopwatch.GetTimestamp();
        try
        {
            await next(context);
        }
        finally
        {
            var route = (context.GetEndpoint() as RouteEndpoint)?.RoutePattern.RawText ?? "unmatched";
            var status = context.RequestAborted.IsCancellationRequested ? 499 : context.Response.StatusCode;
            if (status >= 400 || route is not ("/healthz" or "/readyz"))
            {
                Completed(logger, context.Request.Method, route, status, Stopwatch.GetElapsedTime(start).TotalMilliseconds, correlationId);
            }
        }
    }

    [LoggerMessage(200, LogLevel.Information, "{Method} {Route} returned {StatusCode} in {ElapsedMs:F1} ms ({CorrelationId}).")]
    private static partial void Completed(
        ILogger logger, string method, string route, int statusCode, double elapsedMs, string correlationId);
}
