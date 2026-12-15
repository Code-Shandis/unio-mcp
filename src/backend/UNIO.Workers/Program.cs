using System.Diagnostics.Metrics;
using UNIO.Application.Abstractions;
using UNIO.Domain.Common;
using UNIO.Infrastructure;
using UNIO.Workers;

// unio-control-workers: control-plane background jobs. Outbox relay (Control -> Runtime) and runtime-events consumer (Runtime -> Control acks / worker status).
var builder = Host.CreateApplicationBuilder(args);
builder.Services.AddSingleton<ITenantContext, SystemTenantContext>();
builder.Services.AddInfrastructure(builder.Configuration);
builder.Services.AddOutboxRelay();
builder.Services.AddRuntimeEventsConsumer();
builder.Services.AddHostedService<HeartbeatWorker>();
builder.Services.Configure<HostOptions>(o => o.ShutdownTimeout = TimeSpan.FromSeconds(30));
await builder.Build().RunAsync();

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
