using Serilog.Events;
using Serilog.Formatting;
using Serilog.Formatting.Compact;

namespace Navigation.Observability;

internal sealed class SafeJsonFormatter : ITextFormatter
{
    private readonly RenderedCompactJsonFormatter formatter = new();

    public void Format(LogEvent logEvent, TextWriter output)
    {        
        logEvent.RemovePropertyIfPresent("RequestPath");
        logEvent.RemovePropertyIfPresent("Scope");
        this.formatter.Format(logEvent, output);
    }
}
