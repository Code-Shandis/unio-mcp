using System.Diagnostics.Metrics;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using UNIO.Infrastructure.Persistence;

namespace UNIO.Infrastructure.Messaging;

/// <summary>
/// Exports Control outbox backlog as gauges: how many messages are waiting and how old the oldest is. A relay that is stuck,
/// or a broker that is down, shows up here long before any user notices stale runtime configuration.
/// Gauge callbacks must not touch the database, so a background sampler refreshes cached values.
/// </summary>
public sealed class OutboxMetricsSampler(IServiceScopeFactory scopes, ILogger<OutboxMetricsSampler> log) : BackgroundService
{
    private static readonly Meter Meter = new("UNIO.Control.Outbox");
    private static long _pending;
    private static double _oldestAgeSeconds;

    static OutboxMetricsSampler()
    {
        Meter.CreateObservableGauge("unio_control_outbox_pending", () => Interlocked.Read(ref _pending), description: "Unpublished Control outbox messages");
        Meter.CreateObservableGauge("unio_control_outbox_oldest_pending_age_seconds", () => Volatile.Read(ref _oldestAgeSeconds), unit: "s", description: "Age of the oldest unpublished Control outbox message");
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
        using var scope = scopes.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<UnioDbContext>();
        var q = db.Set<OutboxMessage>().AsNoTracking().Where(m => m.PublishedAt == null);
        var pending = await q.LongCountAsync(ct);
        var oldest = pending == 0 ? (DateTimeOffset?)null : await q.MinAsync(m => (DateTimeOffset?)m.OccurredAt, ct);
        var age = oldest is null ? 0 : Math.Max(0, (now - oldest.Value).TotalSeconds);
        Interlocked.Exchange(ref _pending, pending);
        Volatile.Write(ref _oldestAgeSeconds, age);
        return (pending, age);
    }
}
