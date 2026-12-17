using System.Diagnostics.Metrics;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;
using UNIO.Contracts;
using UNIO.Infrastructure.Persistence;
using UNIO.Messaging;

namespace UNIO.Infrastructure.Messaging;

/// <summary>
/// Control-plane consumer of Runtime -> Control events (config acknowledgements, worker status).
/// Same failure policy as the runtime consumer: untrusted/unsupported/invalid -> DLQ; transient -> requeue until the delivery limit.
/// Control never calls the runtime: this is the only way runtime state reaches Control.
/// </summary>
public sealed class RuntimeEventsConsumer(IServiceScopeFactory scopes, IOptions<MessagingOptions> options, ILogger<RuntimeEventsConsumer> log) : BackgroundService
{
    internal static readonly Meter Meter = new("UNIO.Control.Messaging");
    private static readonly Counter<long> Messages = Meter.CreateCounter<long>("unio_control_runtime_events_total");

    public bool Connected { get; private set; }

    protected override async Task ExecuteAsync(CancellationToken stop)
    {
        var o = options.Value;
        if (string.IsNullOrWhiteSpace(o.SigningKey)) throw new InvalidOperationException("Messaging:SigningKey is required.");
        var backoff = TimeSpan.FromSeconds(1);
        while (!stop.IsCancellationRequested)
        {
            try
            {
                await using var conn = await RabbitTopology.Factory(o).CreateConnectionAsync(stop);
                await using var ch = await conn.CreateChannelAsync(cancellationToken: stop);
                await RabbitTopology.DeclareAsync(ch, stop);
                await ch.BasicQosAsync(0, 10, false, stop);
                var consumer = new AsyncEventingBasicConsumer(ch);
                consumer.ReceivedAsync += (_, ea) => HandleAsync(ch, ea, o.SigningKey, stop);
                await ch.BasicConsumeAsync(Topology.RuntimeEventsQueue, autoAck: false, consumer, stop);
                Connected = true; backoff = TimeSpan.FromSeconds(1);
                log.LogInformation("Control runtime-events consumer connected");

                var closed = new TaskCompletionSource();
                conn.ConnectionShutdownAsync += (_, _) => { closed.TrySetResult(); return Task.CompletedTask; };
                using (stop.Register(() => closed.TrySetResult())) await closed.Task;
            }
            catch (OperationCanceledException) when (stop.IsCancellationRequested) { }
            catch (Exception ex)
            {
                log.LogWarning(ex, "Runtime-events consumer connection failed; retrying in {Delay}s", backoff.TotalSeconds);
                try { await Task.Delay(backoff, stop); } catch (OperationCanceledException) { }
                backoff = TimeSpan.FromSeconds(Math.Min(backoff.TotalSeconds * 2, 30));
            }
            finally { Connected = false; }
        }
    }

    private async Task HandleAsync(IChannel ch, BasicDeliverEventArgs ea, string key, CancellationToken stop)
    {
        var tag = ea.DeliveryTag;
        try
        {
            var sig = ea.BasicProperties.Headers is { } h && h.TryGetValue(MessageSigner.Header, out var v) ? v switch { byte[] b => System.Text.Encoding.UTF8.GetString(b), string s => s, _ => null } : null;
            if (!MessageSigner.Verify(ea.Body.Span, sig, key)) { await Reject(ch, tag, "bad_signature", stop); return; }

            MessageEnvelope? env;
            try { env = JsonSerializer.Deserialize<MessageEnvelope>(ea.Body.Span, EnvelopeJson.Options); } catch (JsonException) { env = null; }
            var supported = env is not null && ((env.Type == MessageTypes.McpServerConfigAck && env.Version == McpServerConfigAckV1.Version)
                                             || (env.Type == MessageTypes.WorkerStatus && env.Version == WorkerStatusV1.Version)
                                             || (env.Type == MessageTypes.McpServerHealth && env.Version == McpServerHealthV1.Version)
                                             || (env.Type == MessageTypes.McpServerCatalog && env.Version == McpServerCatalogV1.Version));
            if (!supported) { await Reject(ch, tag, "unsupported", stop); return; }

            try { await ApplyAsync(env!, stop); }
            catch (InvalidDataException ex) { log.LogWarning(ex, "Rejected {Type} {MessageId}: invalid content", env!.Type, env.MessageId); await Reject(ch, tag, "invalid", stop); return; }
            catch (JsonException ex) { log.LogWarning(ex, "Rejected {MessageId}: unreadable payload", env!.MessageId); await Reject(ch, tag, "invalid", stop); return; }

            Messages.Add(1, new KeyValuePair<string, object?>("outcome", "processed"), new KeyValuePair<string, object?>("type", env!.Type));
            await ch.BasicAckAsync(tag, false, stop);
        }
        catch (OperationCanceledException) { }
        catch (Exception ex)
        {
            log.LogError(ex, "Transient failure processing runtime event {Tag}; requeueing", tag);
            Messages.Add(1, new KeyValuePair<string, object?>("outcome", "transient_error"));
            try { await ch.BasicNackAsync(tag, false, requeue: true, CancellationToken.None); } catch { }
        }
    }

    private async Task Reject(IChannel ch, ulong tag, string outcome, CancellationToken ct)
    {
        log.LogWarning("Rejected runtime event to DLQ: {Outcome}", outcome);
        Messages.Add(1, new KeyValuePair<string, object?>("outcome", outcome));
        await ch.BasicRejectAsync(tag, requeue: false, ct);
    }

    private async Task ApplyAsync(MessageEnvelope env, CancellationToken ct)
    {
        using var strategyScope = scopes.CreateScope();
        var strategy = strategyScope.ServiceProvider.GetRequiredService<UnioDbContext>().Database.CreateExecutionStrategy();
        await strategy.ExecuteAsync(async token =>
        {
            using var scope = scopes.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<UnioDbContext>();
            await using var tx = await db.Database.BeginTransactionAsync(token);

            if (env.Type == MessageTypes.McpServerConfigAck)
            {
                var ack = env.Payload.Deserialize<McpServerConfigAckV1>(EnvelopeJson.Options) ?? throw new InvalidDataException("Empty payload.");
                if (ack.TenantId != env.TenantId || env.TenantId == Guid.Empty) throw new InvalidDataException("Envelope tenant does not match payload tenant.");
                // Transaction-local tenant so RLS applies to (and WITH CHECK validates) this write; cannot leak to pooled connections.
                await db.Database.ExecuteSqlInterpolatedAsync($"SELECT set_config('app.tenant_id', {env.TenantId.ToString()}, true)", token);
                if (!await TryRecordAsync(db, env, token)) { await tx.RollbackAsync(token); return; }
                // Version-guarded upsert: an older or duplicate ack can never regress what Control knows.
                await db.Database.ExecuteSqlInterpolatedAsync($"""
                    INSERT INTO runtime_server_state (server_id, tenant_id, acked_config_version, outcome, runtime_instance_id, acked_at)
                    VALUES ({ack.ServerId}, {ack.TenantId}, {ack.ConfigVersion}, {ack.Outcome}, {ack.RuntimeInstanceId}, {ack.AckedAt})
                    ON CONFLICT (server_id) DO UPDATE SET acked_config_version = EXCLUDED.acked_config_version, outcome = EXCLUDED.outcome,
                        runtime_instance_id = EXCLUDED.runtime_instance_id, acked_at = EXCLUDED.acked_at
                    WHERE runtime_server_state.acked_config_version < EXCLUDED.acked_config_version
                    """, token);
            }
            else if (env.Type == MessageTypes.McpServerHealth)
            {
                var h = env.Payload.Deserialize<McpServerHealthV1>(EnvelopeJson.Options) ?? throw new InvalidDataException("Empty payload.");
                if (h.TenantId != env.TenantId || env.TenantId == Guid.Empty) throw new InvalidDataException("Envelope tenant does not match payload tenant.");
                await db.Database.ExecuteSqlInterpolatedAsync($"SELECT set_config('app.tenant_id', {env.TenantId.ToString()}, true)", token);
                if (!await TryRecordAsync(db, env, token)) { await tx.RollbackAsync(token); return; }
                var status = h.Status.Length > 32 ? h.Status[..32] : h.Status; var err = h.Error is { Length: > 500 } e ? e[..500] : h.Error;
                // Latest probe wins; an older delayed message cannot overwrite a newer result.
                await db.Database.ExecuteSqlInterpolatedAsync($"""
                    INSERT INTO runtime_server_health (server_id, tenant_id, config_version, status, error, tool_count, latency_ms, checked_at, received_at)
                    VALUES ({h.ServerId}, {h.TenantId}, {h.ConfigVersion}, {status}, {err}, {h.ToolCount}, {h.LatencyMs}, {h.CheckedAt}, now())
                    ON CONFLICT (server_id) DO UPDATE SET config_version = EXCLUDED.config_version, status = EXCLUDED.status, error = EXCLUDED.error,
                        tool_count = EXCLUDED.tool_count, latency_ms = EXCLUDED.latency_ms, checked_at = EXCLUDED.checked_at, received_at = now()
                    WHERE runtime_server_health.checked_at <= EXCLUDED.checked_at
                    """, token);
            }
            else if (env.Type == MessageTypes.McpServerCatalog)
            {
                var c = env.Payload.Deserialize<McpServerCatalogV1>(EnvelopeJson.Options) ?? throw new InvalidDataException("Empty payload.");
                if (c.TenantId != env.TenantId || env.TenantId == Guid.Empty) throw new InvalidDataException("Envelope tenant does not match payload tenant.");
                // The sender caps lists, but Control never trusts that: oversized catalogs are invalid, not truncated silently.
                if (c.Tools.Count > McpServerCatalogV1.MaxItems || c.Resources.Count > McpServerCatalogV1.MaxItems || c.Prompts.Count > McpServerCatalogV1.MaxItems)
                    throw new InvalidDataException("Catalog exceeds the item limit.");
                await db.Database.ExecuteSqlInterpolatedAsync($"SELECT set_config('app.tenant_id', {env.TenantId.ToString()}, true)", token);
                if (!await TryRecordAsync(db, env, token)) { await tx.RollbackAsync(token); return; }
                var tools = JsonSerializer.Serialize(c.Tools, EnvelopeJson.Options); var resources = JsonSerializer.Serialize(c.Resources, EnvelopeJson.Options); var prompts = JsonSerializer.Serialize(c.Prompts, EnvelopeJson.Options);
                var proto = c.ProtocolVersion is { Length: > 40 } p ? p[..40] : c.ProtocolVersion; var sname = c.ServerName is { Length: > 200 } n ? n[..200] : c.ServerName; var sver = c.ServerVersion is { Length: > 100 } v2 ? v2[..100] : c.ServerVersion;
                await db.Database.ExecuteSqlInterpolatedAsync($"""
                    INSERT INTO runtime_server_catalog (server_id, tenant_id, config_version, protocol_version, server_name, server_version, tools, resources, prompts, discovered_at, received_at)
                    VALUES ({c.ServerId}, {c.TenantId}, {c.ConfigVersion}, {proto}, {sname}, {sver}, {tools}::jsonb, {resources}::jsonb, {prompts}::jsonb, {c.DiscoveredAt}, now())
                    ON CONFLICT (server_id) DO UPDATE SET config_version = EXCLUDED.config_version, protocol_version = EXCLUDED.protocol_version, server_name = EXCLUDED.server_name,
                        server_version = EXCLUDED.server_version, tools = EXCLUDED.tools, resources = EXCLUDED.resources, prompts = EXCLUDED.prompts,
                        discovered_at = EXCLUDED.discovered_at, received_at = now()
                    WHERE runtime_server_catalog.discovered_at <= EXCLUDED.discovered_at
                    """, token);
            }
            else
            {
                var s = env.Payload.Deserialize<WorkerStatusV1>(EnvelopeJson.Options) ?? throw new InvalidDataException("Empty payload.");
                if (s.InstanceId == Guid.Empty) throw new InvalidDataException("Missing worker instance id.");
                var role = s.Role.Length > 50 ? s.Role[..50] : s.Role; var build = s.BuildVersion.Length > 50 ? s.BuildVersion[..50] : s.BuildVersion;
                await db.Database.ExecuteSqlInterpolatedAsync($"""
                    INSERT INTO runtime_worker (instance_id, role, build_version, started_at, reported_at, last_seen_at, broker_connected, configured_servers)
                    VALUES ({s.InstanceId}, {role}, {build}, {s.StartedAt}, {s.ReportedAt}, now(), {s.BrokerConnected}, {s.ConfiguredServers})
                    ON CONFLICT (instance_id) DO UPDATE SET role = EXCLUDED.role, build_version = EXCLUDED.build_version, reported_at = EXCLUDED.reported_at,
                        last_seen_at = now(), broker_connected = EXCLUDED.broker_connected, configured_servers = EXCLUDED.configured_servers
                    WHERE runtime_worker.reported_at <= EXCLUDED.reported_at
                    """, token);
            }
            await tx.CommitAsync(token);
        }, ct);
    }

    private static async Task<bool> TryRecordAsync(UnioDbContext db, MessageEnvelope env, CancellationToken ct) =>
        await db.Database.ExecuteSqlInterpolatedAsync(
            $"INSERT INTO control_inbox_message (message_id, type, processed_at) VALUES ({env.MessageId}, {env.Type}, now()) ON CONFLICT DO NOTHING", ct) == 1;
}
