namespace Navigation.Observability;

internal sealed class CorrelationHandler(IHttpContextAccessor accessor) : DelegatingHandler
{
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        if (accessor.HttpContext is { } context)
        {
            request.Headers.Remove(RequestDiagnostics.CorrelationIdHeader);
            request.Headers.Add(RequestDiagnostics.CorrelationIdHeader, context.TraceIdentifier);
        }

        return base.SendAsync(request, cancellationToken);
    }
}
