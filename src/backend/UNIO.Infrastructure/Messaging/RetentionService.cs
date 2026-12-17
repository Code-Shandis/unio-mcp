using System.Diagnostics.Metrics;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using UNIO.Infrastructure.Persistence;
using UNIO.Messaging;

namespace UNIO.Infrastructure.Messaging;

/// <summary>Control-plane pruning of messaging bookkeeping so outbox, inbox and worker tables do not grow without bound.</summary>
public sealed class RetentionService(IServiceScopeFactory scopes, IOptions<RetentionOptions> options, ILogger<RetentionService> log) : BackgroundService
{
    private static readonly Meter Meter = new("UNIO.Control.Retention");
    private static readonly Counter<long> Pruned = Meter.CreateCounter<long>("unio_control_retention_pruned_total");

    protected override async Task ExecuteAsync(CancellationToken stop)
    {
        using var timer = new PeriodicTimer(options.Value.Interval);
        do
        {
            try { await RunOnceAsync(DateTimeOffset.UtcNow, stop); }
            catch (OperationCanceledException) when (stop.IsCancellationRequested) { return; }
            catch (Exception ex) { log.LogWarning(ex, "Retention run failed; will retry next interval"); }
        }
        while (await WaitAsync(timer, stop));
    }

    private static async Task<bool> WaitAsync(PeriodicTimer t, CancellationToken ct)
    {
        try { return await t.WaitForNextTickAsync(ct); } catch (OperationCanceledException) { return false; }
    }

    public async Task<(int Outbox, int Inbox, int Workers)> RunOnceAsync(DateTimeOffset now, CancellationToken ct)
    {
        var o = options.Value;
        using var scope = scopes.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<UnioDbContext>();

        var outboxCutoff = now.AddDays(-Math.Max(1, o.PublishedOutboxDays));
        var inboxCutoff = now.AddDays(-Math.Max(1, o.InboxDays));
        var workerCutoff = now.AddHours(-Math.Max(1, o.WorkerHours));

        var outbox = await db.Set<OutboxMessage>().Where(m => m.PublishedAt != null && m.PublishedAt < outboxCutoff).ExecuteDeleteAsync(ct);
        var inbox = await db.Set<ControlInboxMessage>().Where(m => m.ProcessedAt < inboxCutoff).ExecuteDeleteAsync(ct);
        var workers = await db.Set<RuntimeWorker>().Where(w => w.LastSeenAt < workerCutoff).ExecuteDeleteAsync(ct);

        Pruned.Add(outbox, new KeyValuePair<string, object?>("table", "outbox_message"));
        Pruned.Add(inbox, new KeyValuePair<string, object?>("table", "control_inbox_message"));
        Pruned.Add(workers, new KeyValuePair<string, object?>("table", "runtime_worker"));
        if (outbox + inbox + workers > 0) log.LogInformation("Retention pruned outbox={Outbox} inbox={Inbox} workers={Workers}", outbox, inbox, workers);
        return (outbox, inbox, workers);
    }
}
