using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using UNIO.Contracts;
using UNIO.Runtime.Persistence;

namespace UNIO.Runtime.Messaging;

public enum ProcessOutcome { Applied, Duplicate, Stale }

/// <summary>
/// Idempotent, order-tolerant application of control-plane configuration:
/// inbox row (dedupe by MessageId) + version-guarded upsert, in ONE transaction.
/// Redelivery, duplicates and reordering therefore can never corrupt or regress runtime state.
/// </summary>
public sealed class McpConfigProcessor(IDbContextFactory<RuntimeDbContext> dbs)
{
    public async Task<ProcessOutcome> ProcessAsync(MessageEnvelope env, CancellationToken ct)
    {
        var cfg = env.Payload.Deserialize<McpServerConfigV1>(EnvelopeJson.Options) ?? throw new InvalidDataException("Empty payload.");
        if (cfg.TenantId != env.TenantId) throw new InvalidDataException("Envelope tenant does not match payload tenant.");

        // The retrying execution strategy only permits user transactions inside ExecuteAsync; a fresh context per attempt
        // guarantees a retry never sees half-tracked state.
        await using var strategyDb = await dbs.CreateDbContextAsync(ct);
        return await strategyDb.Database.CreateExecutionStrategy().ExecuteAsync(async token =>
        {
            await using var db = await dbs.CreateDbContextAsync(token);
            return await ApplyAsync(db, env, cfg, token);
        }, ct);
    }

    private static async Task<ProcessOutcome> ApplyAsync(RuntimeDbContext db, MessageEnvelope env, McpServerConfigV1 cfg, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(ct);

        var inserted = await db.Database.ExecuteSqlInterpolatedAsync(
            $"INSERT INTO runtime.inbox_message (message_id, type, processed_at) VALUES ({env.MessageId}, {env.Type}, now()) ON CONFLICT DO NOTHING", ct);
        if (inserted == 0) { await tx.RollbackAsync(ct); return ProcessOutcome.Duplicate; }

        var existing = await db.McpServerConfigs.FindAsync([cfg.ServerId], ct);
        if (existing is not null && existing.ConfigVersion >= cfg.ConfigVersion)
        {
            await db.SaveChangesAsync(ct); await tx.CommitAsync(ct);   // remember the message id, change nothing else
            return ProcessOutcome.Stale;
        }
        // Tenant of an existing record must never change (defence against a forged/misrouted message).
        if (existing is not null && existing.TenantId != cfg.TenantId) throw new InvalidDataException("Tenant mismatch for existing server.");

        var row = existing ?? new McpServerConfigRecord { ServerId = cfg.ServerId };
        row.TenantId = cfg.TenantId; row.ConfigVersion = cfg.ConfigVersion; row.Removed = cfg.Removed; row.Enabled = cfg.Enabled;
        row.Name = cfg.Name; row.Transport = cfg.Transport; row.HostingMode = cfg.HostingMode; row.Environment = cfg.Environment;
        row.Endpoint = cfg.Endpoint; row.Command = cfg.Command; row.Arguments = cfg.Arguments;
        row.ConnectTimeoutSeconds = cfg.ConnectTimeoutSeconds; row.MaxRetries = cfg.MaxRetries; row.CredentialSecretRef = cfg.CredentialSecretRef;
        row.ReceivedAt = DateTimeOffset.UtcNow;
        if (existing is null) db.McpServerConfigs.Add(row);

        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return ProcessOutcome.Applied;
    }
}
