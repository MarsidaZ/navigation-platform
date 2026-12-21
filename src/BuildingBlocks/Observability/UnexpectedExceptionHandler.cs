using System.Data.Common;
using Microsoft.AspNetCore.Diagnostics;

namespace Navigation.Observability;

/// <summary>Maps unhandled failures without exposing exception details or input data.</summary>
internal sealed partial class UnexpectedExceptionHandler(ILogger<UnexpectedExceptionHandler> logger) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(HttpContext httpContext, Exception exception, CancellationToken cancellationToken)
    {
        var status = exception switch
        {
            BadHttpRequestException badRequest => badRequest.StatusCode,
            TimeoutException or HttpRequestException => StatusCodes.Status503ServiceUnavailable,
            _ when exception.GetBaseException() is DbException { IsTransient: true } => StatusCodes.Status503ServiceUnavailable,
            _ => StatusCodes.Status500InternalServerError,
        };
        Failed(logger, exception.GetType().Name, status, httpContext.TraceIdentifier);
        await Results.Problem(statusCode: status).ExecuteAsync(httpContext);
        return true;
    }

    [LoggerMessage(201, LogLevel.Error, "{ErrorType} returned {StatusCode} ({CorrelationId}).")]
    private static partial void Failed(ILogger logger, string errorType, int statusCode, string correlationId);
}
