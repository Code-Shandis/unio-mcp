using System.Diagnostics.Metrics;
using OpenTelemetry.Metrics;
using OpenTelemetry.Resources;
using UNIO.Application.Abstractions;
using UNIO.Domain.Common;
using UNIO.Infrastructure;
using UNIO.Workers;

// unio-control-workers: control-plane background jobs. Outbox relay (Control -> Runtime) and runtime-events consumer (Runtime -> Control acks / worker status).
var builder = WebApplication.CreateBuilder(args);
builder.Services.AddSingleton<ITenantContext, SystemTenantContext>();
builder.Services.AddInfrastructure(builder.Configuration);
builder.Services.AddOutboxRelay();
builder.Services.AddRuntimeEventsConsumer();
builder.Services.AddRetention();
builder.Services.AddHostedService<HeartbeatWorker>();
builder.Services.Configure<HostOptions>(o => o.ShutdownTimeout = TimeSpan.FromSeconds(30));

// Metrics only: this process serves no business traffic. /metrics is scraped by Prometheus on the internal network.
builder.Services.AddOpenTelemetry().ConfigureResource(r => r.AddService("unio-control-workers"))
    .WithMetrics(m => m.AddRuntimeInstrumentation().AddMeter("UNIO.*").AddPrometheusExporter());

var app = builder.Build();
app.MapGet("/health/live", () => Results.Ok());
app.MapPrometheusScrapingEndpoint("/metrics");
await app.RunAsync();

namespace UNIO.Workers
{
    /// <summary>The relay works across tenants and never reads tenant-scoped tables, so no tenant is set (RLS fails closed for any such read).</summary>
    internal sealed class SystemTenantContext : ITenantContext
    {
        public TenantId TenantId => default;
        public bool HasTenant => false;
    }

    internal sealed class HeartbeatWorker(ILogger<HeartbeatWorker> log) : BackgroundService
    {
        private static readonly Meter Meter = new("UNIO.Workers");
        private static readonly Counter<long> Beats = Meter.CreateCounter<long>("unio_worker_heartbeats_total");

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            using var timer = new PeriodicTimer(TimeSpan.FromSeconds(30));
            do { Beats.Add(1); log.LogInformation("Control worker heartbeat"); }
            while (await timer.WaitForNextTickAsync(stoppingToken).ConfigureAwait(false));
        }
    }
}
