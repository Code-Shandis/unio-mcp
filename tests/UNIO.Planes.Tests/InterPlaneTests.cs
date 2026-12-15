using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using RabbitMQ.Client;
using UNIO.Contracts;
using UNIO.Messaging;

namespace UNIO.Planes.Tests;

[Collection("planes")]
public class InterPlaneTests(PlanesFixture fx)
{
    private static object Body(string name) => new { name, transport = "StreamableHttp", environment = "Development", endpoint = "https://8.8.8.8/mcp", tags = new[] { "t" } };

    private async Task<(IChannel ch, IConnection conn)> RabbitAsync()
    {
        var o = new MessagingOptions { Host = fx.Rabbit.Hostname, Port = fx.Rabbit.GetMappedPublicPort(5672), User = "unio", Password = "unio_mq_pw" };
        var conn = await RabbitTopology.Factory(o).CreateConnectionAsync();
        var ch = await conn.CreateChannelAsync(new CreateChannelOptions(true, true));
        await RabbitTopology.DeclareAsync(ch);
        return (ch, conn);
    }

    private static MessageEnvelope Envelope(Guid server, Guid tenant, long version, bool enabled = true, Guid? messageId = null, string name = "direct") =>
        new(messageId ?? Guid.NewGuid(), MessageTypes.McpServerConfig, 1, tenant, "corr-test", null, DateTimeOffset.UtcNow,
            JsonSerializer.SerializeToElement(new McpServerConfigV1(server, tenant, version, false, enabled, name, "StreamableHttp", "Remote", "Development", "https://8.8.8.8/x", null, [], 15, 3, null), EnvelopeJson.Options));

    private static async Task PublishAsync(IChannel ch, MessageEnvelope env, string? signatureOverride = null, string key = PlanesFixture.MsgKey)
    {
        var body = JsonSerializer.SerializeToUtf8Bytes(env, EnvelopeJson.Options);
        var props = new BasicProperties { MessageId = env.MessageId.ToString(), DeliveryMode = DeliveryModes.Persistent,
            Headers = new Dictionary<string, object?> { [MessageSigner.Header] = signatureOverride ?? MessageSigner.Sign(body, key) } };
        await ch.BasicPublishAsync(Topology.ControlExchange, MessageTypes.RoutingKey(env.Type, env.Version), true, props, body);
    }

    private async Task<uint> QueueDepthAsync(IChannel ch, string queue) => (await ch.QueueDeclarePassiveAsync(queue)).MessageCount;

    private async Task PurgeAsync(IChannel ch) { await ch.QueuePurgeAsync(Topology.McpConfigDlq); }

    [Fact]
    public async Task Control_change_flows_through_outbox_and_broker_into_the_runtime_read_model()
    {
        using var api = fx.StartControlApi();
        using var workers = await fx.StartControlWorkersAsync();
        using var runtime = await fx.StartRuntimeAsync();
        var tenant = Guid.NewGuid();
        using var c = api.ClientFor(tenant);

        var created = await c.PostAsJsonAsync("/api/v1/mcp-servers", Body("flow-1"));
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var id = (await created.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();

        await using var rdb = fx.RuntimeAdminDb();
        var v1 = await fx.EventuallyAsync(() => rdb.McpServerConfigs.AsNoTracking().FirstOrDefaultAsync(x => x.ServerId == id), r => r is not null);
        Assert.NotNull(v1);
        Assert.Equal((1L, true, false, tenant, "flow-1"), (v1!.ConfigVersion, v1.Enabled, v1.Removed, v1.TenantId, v1.Name));

        await c.PostAsync($"/api/v1/mcp-servers/{id}/disable", null);
        var v2 = await fx.EventuallyAsync(() => rdb.McpServerConfigs.AsNoTracking().FirstAsync(x => x.ServerId == id), r => r.ConfigVersion >= 2);
        Assert.Equal((2L, false), (v2!.ConfigVersion, v2.Enabled));

        await c.DeleteAsync($"/api/v1/mcp-servers/{id}");
        var v3 = await fx.EventuallyAsync(() => rdb.McpServerConfigs.AsNoTracking().FirstAsync(x => x.ServerId == id), r => r.ConfigVersion >= 3);
        Assert.Equal((3L, true), (v3!.ConfigVersion, v3.Removed));
    }

    [Fact]
    public async Task Runtime_database_role_has_no_access_to_control_plane_data()
    {
        await using var conn = new NpgsqlConnection(fx.RuntimeCs);
        await conn.OpenAsync();
        foreach (var sql in new[] { "SELECT count(*) FROM public.mcp_server", "SELECT count(*) FROM public.outbox_message",
                                    "INSERT INTO public.outbox_message (id) VALUES (gen_random_uuid())", "UPDATE public.mcp_server SET name = 'x'" })
        {
            var ex = await Assert.ThrowsAsync<PostgresException>(async () => { await using var cmd = new NpgsqlCommand(sql, conn); await cmd.ExecuteNonQueryAsync(); });
            Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, ex.SqlState);
        }
        await using var ok = new NpgsqlCommand("SELECT count(*) FROM runtime.mcp_server_config", conn);   // its own schema works
        Assert.NotNull(await ok.ExecuteScalarAsync());
    }

    [Fact]
    public async Task Duplicate_and_stale_messages_never_corrupt_runtime_state()
    {
        using var runtime = await fx.StartRuntimeAsync();
        var (ch, conn) = await RabbitAsync(); using var _ = conn; await using var __ = ch;
        var tenant = Guid.NewGuid(); var server = Guid.NewGuid();
        var dup = Envelope(server, tenant, 2, name: "v2");

        await PublishAsync(ch, dup); await PublishAsync(ch, dup);                          // same MessageId delivered twice
        await PublishAsync(ch, Envelope(server, tenant, 1, name: "stale-v1"));              // older version arriving late
        var last = Envelope(server, tenant, 3, enabled: false, name: "v3"); await PublishAsync(ch, last);

        await using var rdb = fx.RuntimeAdminDb();
        var row = await fx.EventuallyAsync(() => rdb.McpServerConfigs.AsNoTracking().FirstOrDefaultAsync(x => x.ServerId == server), r => r?.ConfigVersion == 3);
        Assert.Equal((3L, "v3", false), (row!.ConfigVersion, row.Name, row.Enabled));
        Assert.Equal(1, await rdb.Inbox.CountAsync(i => i.MessageId == dup.MessageId));    // processed exactly once
        Assert.Equal(0u, await QueueDepthAsync(ch, Topology.McpConfigQueue));              // everything acked (nothing stuck)
    }

    [Fact]
    public async Task Tampered_unsigned_and_unsupported_messages_are_dead_lettered_not_applied()
    {
        using var runtime = await fx.StartRuntimeAsync();
        var (ch, conn) = await RabbitAsync(); using var _ = conn; await using var __ = ch;
        await PurgeAsync(ch);
        var tenant = Guid.NewGuid(); var s1 = Guid.NewGuid(); var s2 = Guid.NewGuid(); var s3 = Guid.NewGuid();

        await PublishAsync(ch, Envelope(s1, tenant, 1), signatureOverride: "DEADBEEF");                         // wrong signature
        await PublishAsync(ch, Envelope(s2, tenant, 1), key: "some-other-planes-key-0123456789abcdef");        // signed with a different key
        var unsupported = Envelope(s3, tenant, 1) with { Version = 99 };                                       // unknown contract version
        await PublishAsync(ch, unsupported);

        var depth = await fx.EventuallyAsync(() => QueueDepthAsync(ch, Topology.McpConfigDlq).ContinueWith(t => (uint?)t.Result), d => d >= 3);
        Assert.Equal(3u, depth);
        await using var rdb = fx.RuntimeAdminDb();
        Assert.Equal(0, await rdb.McpServerConfigs.CountAsync(x => x.ServerId == s1 || x.ServerId == s2 || x.ServerId == s3));
    }

    [Fact]
    public async Task Transient_failures_are_retried_then_dead_lettered_and_runtime_recovers()
    {
        using var runtime = await fx.StartRuntimeAsync();
        var (ch, conn) = await RabbitAsync(); using var _ = conn; await using var __ = ch;
        await PurgeAsync(ch);
        var tenant = Guid.NewGuid(); var server = Guid.NewGuid();

        await Admin("REVOKE INSERT ON runtime.inbox_message FROM unio_runtime");     // simulate a persistent database fault
        try
        {
            await PublishAsync(ch, Envelope(server, tenant, 1, name: "poison-by-outage"));
            var depth = await fx.EventuallyAsync(() => QueueDepthAsync(ch, Topology.McpConfigDlq).ContinueWith(t => (uint?)t.Result), d => d >= 1, seconds: 60);
            Assert.Equal(1u, depth);                                                  // delivery limit reached -> DLQ, no infinite loop
        }
        finally { await Admin("GRANT INSERT ON runtime.inbox_message TO unio_runtime"); }

        var healthy = Guid.NewGuid();                                                  // service is healthy again afterwards
        await PublishAsync(ch, Envelope(healthy, tenant, 1, name: "after-recovery"));
        await using var rdb = fx.RuntimeAdminDb();
        Assert.NotNull(await fx.EventuallyAsync(() => rdb.McpServerConfigs.AsNoTracking().FirstOrDefaultAsync(x => x.ServerId == healthy), r => r is not null));
    }

    [Fact]
    public async Task Broker_outage_never_fails_the_control_api_and_the_outbox_drains_on_recovery()
    {
        using var api = fx.StartControlApi();
        using var workers = await fx.StartControlWorkersAsync();
        using var runtime = await fx.StartRuntimeAsync();
        var tenant = Guid.NewGuid(); using var c = api.ClientFor(tenant);

        await fx.Rabbit.ExecAsync(["rabbitmqctl", "stop_app"]);
        try
        {
            var r = await c.PostAsJsonAsync("/api/v1/mcp-servers", Body("during-outage"));
            Assert.Equal(HttpStatusCode.Created, r.StatusCode);                        // control plane unaffected by broker loss
            var id = (await r.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
            await Task.Delay(1500);
            await using var conn = new NpgsqlConnection(fx.AdminCs); await conn.OpenAsync();
            await using var q = new NpgsqlCommand("SELECT count(*) FROM outbox_message WHERE tenant_id = @t AND published_at IS NULL", conn);
            q.Parameters.AddWithValue("t", tenant);
            Assert.Equal(1L, await q.ExecuteScalarAsync());                            // change is durably queued in the outbox

            await fx.Rabbit.ExecAsync(["rabbitmqctl", "start_app"]);
            await using var rdb = fx.RuntimeAdminDb();
            var row = await fx.EventuallyAsync(() => rdb.McpServerConfigs.AsNoTracking().FirstOrDefaultAsync(x => x.ServerId == id), r2 => r2 is not null, seconds: 90);
            Assert.NotNull(row);                                                       // delivered after recovery, nothing lost
        }
        finally { await fx.Rabbit.ExecAsync(["rabbitmqctl", "start_app"]); }
    }

    [Fact]
    public async Task Runtime_keeps_its_configuration_and_keeps_consuming_when_the_control_plane_is_gone()
    {
        Guid id; var tenant = Guid.NewGuid();
        using var runtime = await fx.StartRuntimeAsync();
        {
            using var api = fx.StartControlApi();
            using var workers = await fx.StartControlWorkersAsync();
            using var c = api.ClientFor(tenant);
            id = (await (await c.PostAsJsonAsync("/api/v1/mcp-servers", Body("survives-control"))).Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
            await using var rdb0 = fx.RuntimeAdminDb();
            Assert.NotNull(await fx.EventuallyAsync(() => rdb0.McpServerConfigs.AsNoTracking().FirstOrDefaultAsync(x => x.ServerId == id), r => r is not null));
        }   // api + control workers disposed here: the Control plane is now completely down

        await using var rdb = fx.RuntimeAdminDb();
        Assert.Equal("survives-control", (await rdb.McpServerConfigs.AsNoTracking().FirstAsync(x => x.ServerId == id)).Name);   // state intact

        var (ch, conn) = await RabbitAsync(); using var _ = conn; await using var __ = ch;                                   // and it still processes new input
        var other = Guid.NewGuid();
        await PublishAsync(ch, Envelope(other, tenant, 1, name: "still-consuming"));
        Assert.NotNull(await fx.EventuallyAsync(() => rdb.McpServerConfigs.AsNoTracking().FirstOrDefaultAsync(x => x.ServerId == other), r => r is not null));
    }

    private async Task Admin(string sql) { await using var c = new NpgsqlConnection(fx.AdminCs); await c.OpenAsync(); await using var cmd = new NpgsqlCommand(sql, c); await cmd.ExecuteNonQueryAsync(); }
}
