using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Npgsql;
using RabbitMQ.Client;
using UNIO.Contracts;
using UNIO.Messaging;

namespace UNIO.Planes.Tests;

/// <summary>Runtime -> Control: configuration acknowledgements and worker registration (increment B).</summary>
[Collection("planes")]
public class RuntimeToControlTests(PlanesFixture fx)
{
    private static object Body(string name) => new { name, transport = "StreamableHttp", environment = "Development", endpoint = "https://8.8.8.8/mcp" };
    private record Sync(Guid ServerId, string Name, long DesiredConfigVersion, long? AckedConfigVersion, string SyncState, string Health, string? HealthError, int? ToolCount);
    private record Status(int WorkersOnline, int WorkersTotal, int ServersTotal, int ServersInSync, int ServersPending);

    private async Task<Sync?> SyncOf(HttpClient c, Guid id) =>
        (await c.GetFromJsonAsync<List<Sync>>("/api/v1/runtime/servers", EnvelopeJson.Options))!.FirstOrDefault(x => x.ServerId == id);

    private async Task<Guid> CreateAsync(HttpClient c, string name) =>
        (await (await c.PostAsJsonAsync("/api/v1/mcp-servers", Body(name))).Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();

    private async Task<(IChannel ch, IConnection conn)> RabbitAsync()
    {
        var o = new MessagingOptions { Host = fx.Rabbit.Hostname, Port = fx.Rabbit.GetMappedPublicPort(5672), User = "unio", Password = "unio_mq_pw" };
        var conn = await RabbitTopology.Factory(o).CreateConnectionAsync();
        var ch = await conn.CreateChannelAsync(new CreateChannelOptions(true, true));
        await RabbitTopology.DeclareAsync(ch);
        return (ch, conn);
    }

    private static MessageEnvelope AckEnvelope(Guid server, Guid tenant, long version, Guid? messageId = null) =>
        new(messageId ?? Guid.NewGuid(), MessageTypes.McpServerConfigAck, 1, tenant, "corr-ack", null, DateTimeOffset.UtcNow,
            JsonSerializer.SerializeToElement(new McpServerConfigAckV1(server, tenant, version, McpServerConfigAckV1.Applied, Guid.NewGuid(), DateTimeOffset.UtcNow), EnvelopeJson.Options));

    private static async Task PublishRuntimeEventAsync(IChannel ch, MessageEnvelope env, string? signature = null)
    {
        var body = JsonSerializer.SerializeToUtf8Bytes(env, EnvelopeJson.Options);
        var props = new BasicProperties { MessageId = env.MessageId.ToString(), DeliveryMode = DeliveryModes.Persistent,
            Headers = new Dictionary<string, object?> { [MessageSigner.Header] = signature ?? MessageSigner.Sign(body, PlanesFixture.MsgKey) } };
        await ch.BasicPublishAsync(Topology.RuntimeExchange, MessageTypes.RoutingKey(env.Type, env.Version), true, props, body);
    }

    private async Task<long?> AckedInDbAsync(Guid server)
    {
        await using var c = new NpgsqlConnection(fx.AdminCs); await c.OpenAsync();
        await using var cmd = new NpgsqlCommand("SELECT acked_config_version FROM runtime_server_state WHERE server_id = @s", c);
        cmd.Parameters.AddWithValue("s", server);
        return await cmd.ExecuteScalarAsync() as long?;
    }


    private static MessageEnvelope HealthEnvelope(Guid server, Guid tenant, string status, DateTimeOffset checkedAt, int tools = 0) =>
        new(Guid.NewGuid(), MessageTypes.McpServerHealth, 1, tenant, "corr-health", null, DateTimeOffset.UtcNow,
            JsonSerializer.SerializeToElement(new McpServerHealthV1(server, tenant, 1, status, null, tools, 12, checkedAt), EnvelopeJson.Options));

    [Fact]
    public async Task Probe_result_flows_from_runtime_to_control_and_is_shown_per_server()
    {
        using var api = fx.StartControlApi();
        using var workers = await fx.StartControlWorkersAsync();
        using var runtime = await fx.StartRuntimeAsync();
        using var c = api.ClientFor(Guid.NewGuid());
        var id = await CreateAsync(c, "health-flow");

        var s = await fx.EventuallyAsync(() => SyncOf(c, id), x => x is { Health: not "unknown" }, seconds: 90);
        Assert.NotNull(s);
        Assert.Contains(s!.Health, new[] { "unreachable", "timeout", "healthy" });   // 8.8.8.8 is not an MCP server; what matters is that a verdict arrived
        Assert.NotEqual("blocked", s.Health);                                          // public address passes the egress guard
    }

    private static MessageEnvelope CatalogEnvelope(Guid server, Guid tenant, DateTimeOffset at, params string[] tools) =>
        new(Guid.NewGuid(), MessageTypes.McpServerCatalog, 1, tenant, "corr-cat", null, DateTimeOffset.UtcNow,
            JsonSerializer.SerializeToElement(new McpServerCatalogV1(server, tenant, 1, "2025-06-18", "demo", "1.2", tools.Select(n => new CatalogItem(n, n + " tool")).ToList(),
                [new CatalogItem("docs://readme", null)], [], at), EnvelopeJson.Options));

    private record Catalog(bool Discovered, bool Stale, string? ProtocolVersion, string? ServerName, List<Entry> Tools, List<Entry> Resources, List<Entry> Prompts);
    private record Entry(string Name, string? Description);

    [Fact]
    public async Task Catalog_reaches_control_is_tenant_isolated_and_older_reports_never_win()
    {
        using var api = fx.StartControlApi();
        using var workers = await fx.StartControlWorkersAsync();
        var tenantA = Guid.NewGuid(); var tenantB = Guid.NewGuid();
        using var a = api.ClientFor(tenantA); using var b = api.ClientFor(tenantB);
        var id = await CreateAsync(a, "catalog-flow");
        var (ch, conn) = await RabbitAsync();
        await using var _c = conn; await using var _ch = ch;

        var none = await a.GetFromJsonAsync<Catalog>($"/api/v1/runtime/servers/{id}/catalog", EnvelopeJson.Options);
        Assert.False(none!.Discovered);                                  // exists, nothing reported yet

        var t = DateTimeOffset.UtcNow;
        await PublishRuntimeEventAsync(ch, CatalogEnvelope(id, tenantA, t, "alpha", "beta"));
        var cat = await fx.EventuallyAsync(() => a.GetFromJsonAsync<Catalog>($"/api/v1/runtime/servers/{id}/catalog", EnvelopeJson.Options), x => x is { Discovered: true });
        Assert.Equal(["alpha", "beta"], cat!.Tools.Select(x => x.Name).ToArray());
        Assert.Equal(("2025-06-18", "demo", false), (cat.ProtocolVersion, cat.ServerName, cat.Stale));
        Assert.Single(cat.Resources);

        await PublishRuntimeEventAsync(ch, CatalogEnvelope(id, tenantA, t.AddMinutes(-5), "stale-one"));   // delayed, older
        await Task.Delay(1500);
        Assert.Equal(2, (await a.GetFromJsonAsync<Catalog>($"/api/v1/runtime/servers/{id}/catalog", EnvelopeJson.Options))!.Tools.Count);

        Assert.Equal(HttpStatusCode.NotFound, (await b.GetAsync($"/api/v1/runtime/servers/{id}/catalog")).StatusCode);   // other tenants cannot see it
    }

    [Fact]
    public async Task Catalog_over_the_item_limit_is_rejected_not_stored()
    {
        using var api = fx.StartControlApi();
        using var workers = await fx.StartControlWorkersAsync();
        var tenant = Guid.NewGuid();
        using var c = api.ClientFor(tenant);
        var id = await CreateAsync(c, "catalog-big");
        var (ch, conn) = await RabbitAsync();
        await using var _c = conn; await using var _ch = ch;

        await PublishRuntimeEventAsync(ch, CatalogEnvelope(id, tenant, DateTimeOffset.UtcNow, Enumerable.Range(0, McpServerCatalogV1.MaxItems + 1).Select(i => "t" + i).ToArray()));
        await Task.Delay(2000);
        Assert.False((await c.GetFromJsonAsync<Catalog>($"/api/v1/runtime/servers/{id}/catalog", EnvelopeJson.Options))!.Discovered);
    }

    [Fact]
    public async Task Health_is_tenant_isolated_and_older_reports_never_overwrite_newer_ones()
    {
        using var api = fx.StartControlApi();
        using var workers = await fx.StartControlWorkersAsync();
        var tenantA = Guid.NewGuid(); var tenantB = Guid.NewGuid();
        using var a = api.ClientFor(tenantA); using var b = api.ClientFor(tenantB);
        var id = await CreateAsync(a, "health-order");
        var (ch, conn) = await RabbitAsync();
        await using var _c = conn; await using var _ch = ch;

        var t = DateTimeOffset.UtcNow;
        await PublishRuntimeEventAsync(ch, HealthEnvelope(id, tenantA, "healthy", t, tools: 3));
        var s = await fx.EventuallyAsync(() => SyncOf(a, id), x => x is { Health: "healthy" });
        Assert.Equal(3, s!.ToolCount);

        await PublishRuntimeEventAsync(ch, HealthEnvelope(id, tenantA, "unreachable", t.AddMinutes(-5)));   // delayed, older
        await Task.Delay(1500);
        Assert.Equal("healthy", (await SyncOf(a, id))!.Health);

        await PublishRuntimeEventAsync(ch, HealthEnvelope(id, tenantA, "unreachable", t.AddSeconds(30)));    // genuinely newer
        Assert.NotNull(await fx.EventuallyAsync(() => SyncOf(a, id), x => x is { Health: "unreachable" }));

        Assert.Null(await SyncOf(b, id));   // other tenants cannot see it
    }

    [Fact]
    public async Task Runtime_acknowledges_each_applied_version_and_control_shows_it_in_sync()
    {
        using var api = fx.StartControlApi();
        using var workers = await fx.StartControlWorkersAsync();
        using var runtime = await fx.StartRuntimeAsync();
        using var c = api.ClientFor(Guid.NewGuid());

        var id = await CreateAsync(c, "ack-1");
        var s1 = await fx.EventuallyAsync(() => SyncOf(c, id), s => s is { SyncState: "InSync" });
        Assert.Equal(("InSync", 1L, 1L), (s1!.SyncState, s1.DesiredConfigVersion, s1.AckedConfigVersion));

        await c.PostAsync($"/api/v1/mcp-servers/{id}/disable", null);
        var s2 = await fx.EventuallyAsync(() => SyncOf(c, id), s => s is { AckedConfigVersion: 2 });
        Assert.Equal(("InSync", 2L, 2L), (s2!.SyncState, s2.DesiredConfigVersion, s2.AckedConfigVersion));
    }

    [Fact]
    public async Task Runtime_worker_registers_and_control_reports_it_online()
    {
        using var api = fx.StartControlApi();
        using var workers = await fx.StartControlWorkersAsync();
        using var runtime = await fx.StartRuntimeAsync();
        using var c = api.ClientFor(Guid.NewGuid());

        var st = await fx.EventuallyAsync(() => c.GetFromJsonAsync<Status>("/api/v1/runtime/status", EnvelopeJson.Options), s => s is { WorkersOnline: > 0 });
        Assert.True(st!.WorkersOnline >= 1, "a started runtime must register as an online worker");
    }

    [Fact]
    public async Task Sync_state_is_tenant_isolated_in_the_api_and_in_the_database()
    {
        using var api = fx.StartControlApi();
        using var workers = await fx.StartControlWorkersAsync();
        using var runtime = await fx.StartRuntimeAsync();
        var (ta, tb) = (Guid.NewGuid(), Guid.NewGuid());
        using var a = api.ClientFor(ta); using var b = api.ClientFor(tb);

        var id = await CreateAsync(a, "iso-1");
        await fx.EventuallyAsync(() => SyncOf(a, id), s => s is { SyncState: "InSync" });

        Assert.Null(await SyncOf(b, id));   // API: tenant B cannot see tenant A's runtime state

        // Database: the same fail-closed policy as mcp_server, exercised as the real unio_app role.
        async Task<long> CountAs(string? tenant)
        {
            await using var conn = new NpgsqlConnection(fx.AppCs); await conn.OpenAsync();
            await using var cmd = new NpgsqlCommand(tenant is null ? "SELECT count(*) FROM runtime_server_state"
                : "SELECT set_config('app.tenant_id', @t, false); SELECT count(*) FROM runtime_server_state", conn);
            if (tenant is not null) cmd.Parameters.AddWithValue("t", tenant);
            await using var r = await cmd.ExecuteReaderAsync();
            if (tenant is not null) await r.NextResultAsync();
            await r.ReadAsync(); return r.GetInt64(0);
        }
        Assert.Equal(0, await CountAs(null));                       // no tenant -> nothing
        Assert.Equal(0, await CountAs(tb.ToString()));              // wrong tenant -> nothing
        Assert.True(await CountAs(ta.ToString()) >= 1);             // right tenant -> its rows
    }

    [Fact]
    public async Task Server_is_pending_while_the_runtime_is_down_and_converges_when_it_returns()
    {
        using var api = fx.StartControlApi();
        using var workers = await fx.StartControlWorkersAsync();
        using var c = api.ClientFor(Guid.NewGuid());
        var rt = await fx.StartRuntimeAsync();
        var id = await CreateAsync(c, "pending-1");
        await fx.EventuallyAsync(() => SyncOf(c, id), s => s is { SyncState: "InSync" });

        await rt.StopAsync(); rt.Dispose();                          // runtime outage
        Assert.Equal(HttpStatusCode.OK, (await c.PostAsync($"/api/v1/mcp-servers/{id}/disable", null)).StatusCode);   // Control is unaffected
        await Task.Delay(2500);
        var during = await SyncOf(c, id);
        Assert.Equal(("Pending", 2L, 1L), (during!.SyncState, during.DesiredConfigVersion, during.AckedConfigVersion));

        using var rt2 = await fx.StartRuntimeAsync();                // runtime returns and drains its queue
        var after = await fx.EventuallyAsync(() => SyncOf(c, id), s => s is { SyncState: "InSync" });
        Assert.Equal(("InSync", 2L), (after!.SyncState, after.AckedConfigVersion));
    }

    [Fact]
    public async Task Acks_accumulate_while_control_consumer_is_down_and_are_delivered_when_it_returns()
    {
        var (server, tenant) = (Guid.NewGuid(), Guid.NewGuid());
        var (ch, conn) = await RabbitAsync();
        using var _ = conn; using var __ = ch;
        // Control has NO consumer. Feed the runtime a config directly (Control -> Runtime) and let it ack.
        using var runtime = await fx.StartRuntimeAsync();
        var cfg = new MessageEnvelope(Guid.NewGuid(), MessageTypes.McpServerConfig, 1, tenant, "corr", null, DateTimeOffset.UtcNow,
            JsonSerializer.SerializeToElement(new McpServerConfigV1(server, tenant, 1, false, true, "offline-ack", "StreamableHttp", "Remote", "Development", "https://8.8.8.8/x", null, [], 15, 3, null), EnvelopeJson.Options));
        var body = JsonSerializer.SerializeToUtf8Bytes(cfg, EnvelopeJson.Options);
        await ch.BasicPublishAsync(Topology.ControlExchange, MessageTypes.RoutingKey(cfg.Type, 1), true,
            new BasicProperties { MessageId = cfg.MessageId.ToString(), DeliveryMode = DeliveryModes.Persistent, Headers = new Dictionary<string, object?> { [MessageSigner.Header] = MessageSigner.Sign(body, PlanesFixture.MsgKey) } }, body);

        Assert.Null(await AckedInDbAsync(server));
        await fx.EventuallyAsync(async () => (await ch.QueueDeclarePassiveAsync(Topology.RuntimeEventsQueue)).MessageCount, d => d >= 1);
        Assert.Null(await AckedInDbAsync(server));                   // still waiting in the broker, not lost

        using var workers = await fx.StartControlWorkersAsync();     // Control returns
        var acked = await fx.EventuallyAsync(() => AckedInDbAsync(server), v => v is not null);
        Assert.Equal(1L, acked);
    }

    [Fact]
    public async Task Runtime_reacknowledges_held_configuration_at_startup()
    {
        // Configuration the runtime already holds but never acknowledged (e.g. applied before acks existed, or the ack was lost).
        var (server, tenant) = (Guid.NewGuid(), Guid.NewGuid());
        await using (var rdb = fx.RuntimeAdminDb())
        {
            rdb.McpServerConfigs.Add(new UNIO.Runtime.Persistence.McpServerConfigRecord
            {
                ServerId = server, TenantId = tenant, ConfigVersion = 4, Enabled = true, Name = "held", Transport = "StreamableHttp", HostingMode = "Remote",
                Environment = "Development", Endpoint = "https://8.8.8.8/x", ReceivedAt = DateTimeOffset.UtcNow,
            });
            await rdb.SaveChangesAsync();
        }
        using var workers = await fx.StartControlWorkersAsync();
        Assert.Null(await AckedInDbAsync(server));
        using var runtime = await fx.StartRuntimeAsync();
        Assert.Equal(4L, await fx.EventuallyAsync(() => AckedInDbAsync(server), v => v is not null));
    }

    [Fact]
    public async Task Older_or_duplicate_acks_never_regress_and_untrusted_acks_are_dead_lettered()
    {
        using var workers = await fx.StartControlWorkersAsync();
        var (ch, conn) = await RabbitAsync();
        using var _ = conn; using var __ = ch;
        var (server, tenant) = (Guid.NewGuid(), Guid.NewGuid());

        var five = AckEnvelope(server, tenant, 5);
        await PublishRuntimeEventAsync(ch, five);
        await fx.EventuallyAsync(() => AckedInDbAsync(server), v => v == 5);
        await PublishRuntimeEventAsync(ch, AckEnvelope(server, tenant, 3));   // older version
        await PublishRuntimeEventAsync(ch, five);                              // duplicate message id
        await PublishRuntimeEventAsync(ch, AckEnvelope(server, tenant, 6));    // newer: proves the consumer kept up with the above
        await fx.EventuallyAsync(() => AckedInDbAsync(server), v => v == 6);
        Assert.Equal(6L, await AckedInDbAsync(server));

        var other = Guid.NewGuid();
        var dlqBefore = (await ch.QueueDeclarePassiveAsync(Topology.RuntimeEventsDlq)).MessageCount;
        await PublishRuntimeEventAsync(ch, AckEnvelope(other, tenant, 1), signature: "AAAA");                                   // bad signature
        await PublishRuntimeEventAsync(ch, AckEnvelope(other, Guid.Empty, 1));                                                  // nil tenant (invalid content)
        var dlq = await fx.EventuallyAsync(async () => (await ch.QueueDeclarePassiveAsync(Topology.RuntimeEventsDlq)).MessageCount, d => d >= dlqBefore + 2);
        Assert.Equal(dlqBefore + 2, dlq);
        Assert.Null(await AckedInDbAsync(other));                    // nothing untrusted was applied
    }
}
