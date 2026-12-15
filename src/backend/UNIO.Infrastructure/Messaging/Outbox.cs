using System.Diagnostics;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using UNIO.Contracts;
using UNIO.Domain.McpServers;

namespace UNIO.Infrastructure.Messaging;

/// <summary>Transactional outbox row. Written in the same transaction as the business change; published by the relay.</summary>
public sealed class OutboxMessage
{
    public Guid Id { get; set; }
    public Guid TenantId { get; set; }
    public string Type { get; set; } = "";
    public int Version { get; set; }
    public string RoutingKey { get; set; } = "";
    public string Payload { get; set; } = "";   // jsonb
    public string CorrelationId { get; set; } = "";
    public string? TraceParent { get; set; }
    public DateTimeOffset OccurredAt { get; set; }
    public DateTimeOffset? PublishedAt { get; set; }
    public int Attempts { get; set; }
    public string? LastError { get; set; }
}

/// <summary>
/// Turns McpServer changes into outbox rows inside the SAME SaveChanges transaction, so a change is published
/// if and only if it was committed (no dual-write). Payload is a full snapshot guarded by ConfigVersion.
/// </summary>
public sealed class OutboxInterceptor : SaveChangesInterceptor
{
    public override ValueTask<InterceptionResult<int>> SavingChangesAsync(DbContextEventData e, InterceptionResult<int> result, CancellationToken ct = default)
    {
        if (e.Context is { } db) Capture(db);
        return ValueTask.FromResult(result);
    }

    public override InterceptionResult<int> SavingChanges(DbContextEventData e, InterceptionResult<int> result)
    {
        if (e.Context is { } db) Capture(db);
        return result;
    }

    private static void Capture(DbContext db)
    {
        var changed = db.ChangeTracker.Entries<McpServer>()
            .Where(x => x.State is EntityState.Added or EntityState.Modified).Select(x => x.Entity).ToList();

        foreach (var s in changed)
        {
            var payload = new McpServerConfigV1(
                s.Id, s.TenantId, s.ConfigVersion, Removed: s.IsDeleted, Enabled: s.Status != McpServerStatus.Disabled && !s.IsDeleted,
                s.Name, s.Transport.ToString(), s.HostingMode.ToString(), s.Environment.ToString(), s.Endpoint?.ToString(), s.Command,
                s.Arguments.ToArray(), s.ConnectTimeoutSeconds, s.MaxRetries, s.CredentialSecretRef);

            db.Set<OutboxMessage>().Add(new OutboxMessage
            {
                Id = Guid.NewGuid(),
                TenantId = s.TenantId,
                Type = MessageTypes.McpServerConfig,
                Version = McpServerConfigV1.Version,
                RoutingKey = MessageTypes.RoutingKey(MessageTypes.McpServerConfig, McpServerConfigV1.Version),
                Payload = JsonSerializer.Serialize(payload, EnvelopeJson.Options),
                CorrelationId = Activity.Current?.GetBaggageItem("unio.correlation_id") ?? Activity.Current?.TraceId.ToString() ?? Guid.NewGuid().ToString("n"),
                TraceParent = Activity.Current?.Id,
                OccurredAt = DateTimeOffset.UtcNow,
            });
        }
    }
}
