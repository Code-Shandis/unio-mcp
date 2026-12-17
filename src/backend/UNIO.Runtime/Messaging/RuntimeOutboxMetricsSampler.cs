using System.Diagnostics.Metrics;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using UNIO.Runtime.Persistence;

namespace UNIO.Runtime.Messaging;

/// <summary>Exports the Runtime outbox backlog (acks, health, worker status waiting to reach Control) as gauges.</summary>
public sealed class RuntimeOutboxMetricsSampler(IDbContextFactory<RuntimeDbContext> dbs, ILogger<RuntimeOutboxMetricsSampler> log) : BackgroundService
{
    private static readonly Meter Meter = new("UNIO.Runtime.Outbox");
    private static long _pending;
    private static double _oldestAgeSeconds;

    static RuntimeOutboxMetricsSampler()
    {
        Meter.CreateObservableGauge("unio_runtime_outbox_pending", () => Interlocked.Read(ref _pending), description: "Unpublished Runtime outbox messages");
        Meter.CreateObservableGauge("unio_runtime_outbox_oldest_pending_age_seconds", () => Volatile.Read(ref _oldestAgeSeconds), unit: "s", description: "Age of the oldest unpublished Runtime outbox message");
    }

    protected override async Task ExecuteAsync(CancellationToken stop)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(15));
        do
        {
            try { await SampleAsync(DateTimeOffset.UtcNow, stop); }
            catch (OperationCanceledException) when (stop.IsCancellationRequested) { return; }
            catch (Exception ex) { log.LogWarning(ex, "Outbox metrics sampling failed"); }
        }
        while (await WaitAsync(timer, stop));
    }

    private static async Task<bool> WaitAsync(PeriodicTimer t, CancellationToken ct)
    {
        try { return await t.WaitForNextTickAsync(ct); } catch (OperationCanceledException) { return false; }
    }

    public async Task<(long Pending, double OldestAgeSeconds)> SampleAsync(DateTimeOffset now, CancellationToken ct)
    {
        await using var db = await dbs.CreateDbContextAsync(ct);
        var q = db.Outbox.AsNoTracking().Where(m => m.PublishedAt == null);
        var pending = await q.LongCountAsync(ct);
        var oldest = pending == 0 ? (DateTimeOffset?)null : await q.MinAsync(m => (DateTimeOffset?)m.OccurredAt, ct);
        var age = oldest is null ? 0 : Math.Max(0, (now - oldest.Value).TotalSeconds);
        Interlocked.Exchange(ref _pending, pending);
        Volatile.Write(ref _oldestAgeSeconds, age);
        return (pending, age);
    }
}
