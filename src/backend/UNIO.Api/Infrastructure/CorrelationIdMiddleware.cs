using System.Diagnostics;
using Serilog.Context;

namespace UNIO.Api.Infrastructure;

public sealed partial class CorrelationIdMiddleware(RequestDelegate next)
{
    public const string Header = "X-Correlation-ID";

    public async Task InvokeAsync(HttpContext ctx)
    {
        var incoming = ctx.Request.Headers[Header].FirstOrDefault();
        // Accept only sane caller-supplied values (prevents log injection / header bloat).
        var id = incoming is { Length: > 0 and <= 64 } && SafeId().IsMatch(incoming) ? incoming : Guid.NewGuid().ToString("n");
        ctx.TraceIdentifier = id;
        ctx.Response.Headers[Header] = id;
        Activity.Current?.SetTag("unio.correlation_id", id);
        using (LogContext.PushProperty("CorrelationId", id)) await next(ctx);
    }

    [System.Text.RegularExpressions.GeneratedRegex("^[A-Za-z0-9_-]+$")]
    private static partial System.Text.RegularExpressions.Regex SafeId();
}
