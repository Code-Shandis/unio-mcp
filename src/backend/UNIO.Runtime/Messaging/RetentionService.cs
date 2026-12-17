using System.Diagnostics.Metrics;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using UNIO.Messaging;
using UNIO.Runtime.Persistence;

namespace UNIO.Runtime.Messaging;

/// <summary>Runtime-plane pruning of its own outbox and inbox. Unpublished outbox rows are never deleted.</summary>
public sealed class RuntimeRetentionService(IDbContextFactory<RuntimeDbContext> dbs, IOptions<RetentionOptions> options, ILogger<RuntimeRetentionService> log) : BackgroundService
{
    private static readonly Meter Meter = new("UNIO.Runtime.Retention");
    private static readonly Counter<long> Pruned = Meter.CreateCounter<long>("unio_runtime_retention_pruned_total");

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

    public async Task<(int Outbox, int Inbox)> RunOnceAsync(DateTimeOffset now, CancellationToken ct)
    {
        var o = options.Value;
        await using var db = await dbs.CreateDbContextAsync(ct);
        var outboxCutoff = now.AddDays(-Math.Max(1, o.PublishedOutboxDays));
        var inboxCutoff = now.AddDays(-Math.Max(1, o.InboxDays));

        var outbox = await db.Outbox.Where(m => m.PublishedAt != null && m.PublishedAt < outboxCutoff).ExecuteDeleteAsync(ct);
        var inbox = await db.Inbox.Where(m => m.ProcessedAt < inboxCutoff).ExecuteDeleteAsync(ct);

        Pruned.Add(outbox, new KeyValuePair<string, object?>("table", "outbox_message"));
        Pruned.Add(inbox, new KeyValuePair<string, object?>("table", "inbox_message"));
        if (outbox + inbox > 0) log.LogInformation("Retention pruned outbox={Outbox} inbox={Inbox}", outbox, inbox);
        return (outbox, inbox);
    }
}
