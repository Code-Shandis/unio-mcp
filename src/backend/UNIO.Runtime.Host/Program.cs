using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using OpenTelemetry.Metrics;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;
using UNIO.Runtime;
using UNIO.Runtime.Messaging;
using UNIO.Runtime.Persistence;

// `UNIO.Runtime.Host --healthcheck` for container HEALTHCHECK (chiseled image has no curl).
if (args.Contains("--healthcheck"))
{
    using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(3) };
    try { return (await http.GetAsync("http://localhost:8081/health/live")).IsSuccessStatusCode ? 0 : 1; }
    catch (HttpRequestException) { return 1; }
    catch (TaskCanceledException) { return 1; }
}

var builder = WebApplication.CreateBuilder(args);

// `--migrate`: applies the RUNTIME schema migrations with an admin connection (never the runtime role) and exits.
if (args.Contains("--migrate"))
{
    var admin = builder.Configuration.GetConnectionString("RuntimeMigrations") ?? throw new InvalidOperationException("ConnectionStrings:RuntimeMigrations is required.");
    await using var db = new RuntimeDbContext(RuntimeDb.Options(admin));
    await db.Database.MigrateAsync();
    Console.WriteLine("Runtime migrations applied");
    return 0;
}

builder.Services.AddRuntime(builder.Configuration);
builder.Services.AddHealthChecks()
    .AddNpgSql(builder.Configuration.GetConnectionString("Runtime")!, name: "runtime-db", tags: ["ready"])
    .AddCheck<ConsumerHealthCheck>("config-consumer", failureStatus: HealthStatus.Degraded, tags: ["ready"]);

// Telemetry is fire-and-forget: an unavailable collector never affects execution.
builder.Services.AddOpenTelemetry().ConfigureResource(r => r.AddService("unio-runtime"))
    .WithTracing(t => { t.AddAspNetCoreInstrumentation().AddSource("UNIO.*"); if (builder.Configuration["Otel:Endpoint"] is not null) t.AddOtlpExporter(); })
    .WithMetrics(m => m.AddAspNetCoreInstrumentation().AddRuntimeInstrumentation().AddMeter("UNIO.*").AddPrometheusExporter());

var app = builder.Build();
app.MapHealthChecks("/health/live", new() { Predicate = _ => false });
app.MapHealthChecks("/health/ready", new() { Predicate = c => c.Tags.Contains("ready") });
app.MapPrometheusScrapingEndpoint("/metrics");
await app.RunAsync();
return 0;

internal sealed class ConsumerHealthCheck(McpConfigConsumer consumer) : IHealthCheck
{
    public Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken ct = default) =>
        Task.FromResult(consumer.Connected ? HealthCheckResult.Healthy() : HealthCheckResult.Degraded("Message broker not connected; runtime continues with persisted configuration."));
}
