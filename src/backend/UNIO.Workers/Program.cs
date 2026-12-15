using System.Diagnostics.Metrics;
using UNIO.Workers;

var builder = Host.CreateApplicationBuilder(args);
builder.Services.AddHostedService<HeartbeatWorker>();
builder.Services.Configure<HostOptions>(o => o.ShutdownTimeout = TimeSpan.FromSeconds(30)); // graceful drain
await builder.Build().RunAsync();

namespace UNIO.Workers
{
    /// <summary>
    /// Phase 1 foundation: proves the worker host starts, emits metrics and shuts down gracefully.
    /// Health probing (Phase 3), orchestration (Phase 5) and retention jobs plug in as further hosted services.
    /// </summary>
    internal sealed class HeartbeatWorker(ILogger<HeartbeatWorker> log) : BackgroundService
    {
        private static readonly Meter Meter = new("UNIO.Workers");
        private static readonly Counter<long> Beats = Meter.CreateCounter<long>("unio_worker_heartbeats_total");

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            using var timer = new PeriodicTimer(TimeSpan.FromSeconds(30));
            do
            {
                Beats.Add(1);
                log.LogInformation("Worker heartbeat");
            } while (await timer.WaitForNextTickAsync(stoppingToken).ConfigureAwait(false));
        }
    }
}
