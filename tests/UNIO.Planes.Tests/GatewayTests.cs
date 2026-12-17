using Microsoft.EntityFrameworkCore;
using System.Net;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using ModelContextProtocol.Server;
using System.ComponentModel;
using UNIO.Runtime.Gateway;

namespace UNIO.Planes.Tests;

public class EndpointGuardTests
{
    private static EndpointGuard Guard(bool allowPrivate = false, params string[] resolvesTo) =>
        new(new GatewayOptions { AllowPrivateNetworks = allowPrivate }, (_, _) => Task.FromResult(resolvesTo.Select(IPAddress.Parse).ToArray()));

    [Theory]
    [InlineData("http://127.0.0.1/mcp")]
    [InlineData("http://[::1]/mcp")]
    [InlineData("http://10.0.0.5/mcp")]
    [InlineData("http://172.16.4.1/mcp")]
    [InlineData("http://192.168.1.1/mcp")]
    [InlineData("http://169.254.169.254/latest/meta-data")]
    [InlineData("http://[::ffff:127.0.0.1]/mcp")]
    [InlineData("http://[fd00::1]/mcp")]
    [InlineData("http://0.0.0.0/mcp")]
    [InlineData("http://100.64.0.1/mcp")]
    public async Task Internal_literals_are_blocked(string url) => Assert.False((await Guard().CheckAsync(url, default)).Allowed);

    [Theory]
    [InlineData("file:///etc/passwd")]
    [InlineData("ftp://example.com/x")]
    [InlineData("not a url")]
    [InlineData("http://user:pw@example.com/mcp")]
    [InlineData(null)]
    public async Task Bad_schemes_and_forms_are_blocked(string? url) => Assert.False((await Guard(false, "93.184.216.34").CheckAsync(url, default)).Allowed);

    [Fact]
    public async Task Hostname_resolving_to_internal_address_is_blocked() =>
        Assert.False((await Guard(false, "10.1.2.3").CheckAsync("https://innocent.example.com/mcp", default)).Allowed);

    [Fact]
    public async Task Mixed_dns_answer_with_any_internal_address_is_blocked() =>
        Assert.False((await Guard(false, "93.184.216.34", "169.254.169.254").CheckAsync("https://rebind.example.com/mcp", default)).Allowed);

    [Fact]
    public async Task Public_address_is_allowed_and_pinned()
    {
        var r = await Guard(false, "93.184.216.34").CheckAsync("https://example.com/mcp", default);
        Assert.True(r.Allowed);
        Assert.Equal(IPAddress.Parse("93.184.216.34"), r.PinnedAddress);
    }

    [Fact]
    public async Task Private_networks_can_be_enabled_for_development() =>
        Assert.True((await Guard(true).CheckAsync("http://127.0.0.1:5000/mcp", default)).Allowed);
}

public class McpProberTests : IAsyncLifetime
{
    private WebApplication _server = null!;
    private string _url = "";

    public async Task InitializeAsync()
    {
        var b = WebApplication.CreateBuilder();
        b.WebHost.UseKestrel(k => k.Listen(IPAddress.Loopback, 0));
        b.Services.AddMcpServer().WithHttpTransport(o => o.Stateless = true).WithTools<EchoToolsHolder>().WithResources<DocsHolder>().WithPrompts<PromptsHolder>();
        _server = b.Build();
        _server.MapMcp("/mcp");
        await _server.StartAsync();
        _url = _server.Urls.First().Replace("[::1]", "127.0.0.1") + "/mcp";
    }
    public async Task DisposeAsync() { await _server.StopAsync(); await _server.DisposeAsync(); }

    [McpServerToolType] public sealed class EchoToolsHolder
    {
        [McpServerTool, Description("Echo")] public string Echo(string message) => message;
        [McpServerTool, Description("Ping")] public string Ping() => "pong";
    }

    [McpServerResourceType] public sealed class DocsHolder
    {
        [McpServerResource(UriTemplate = "docs://readme", Name = "readme"), Description("The readme")] public string Readme() => "hello";
    }

    [McpServerPromptType] public sealed class PromptsHolder
    {
        [McpServerPrompt(Name = "summarize"), Description("Summarize text")] public string Summarize(string text) => "Summarize: " + text;
    }

    private static McpProber Prober(bool allowPrivate) => new(new EndpointGuard(new GatewayOptions { AllowPrivateNetworks = allowPrivate }));

    [Fact]
    public async Task Probes_a_real_streamable_http_server_and_counts_tools()
    {
        var r = await Prober(true).ProbeAsync(_url, 10, default);
        Assert.True(r.Healthy, r.Error);
        Assert.Equal("healthy", r.Status);
        Assert.Equal(2, r.ToolCount);
    }

    [Fact]
    public async Task Discovers_tools_resources_prompts_and_the_negotiated_protocol()
    {
        var r = await Prober(true).ProbeAsync(_url, 10, default);
        var d = r.Discovery!;
        Assert.NotNull(d);
        Assert.Equal(["echo", "ping"], d.Tools.Select(t => t.Name).Order().ToArray());
        Assert.Equal("Echo", d.Tools.Single(t => t.Name == "echo").Description);
        Assert.Contains(d.Resources, x => x.Name == "docs://readme");
        Assert.Contains(d.Prompts, x => x.Name == "summarize" && x.Description == "Summarize text");
        Assert.False(string.IsNullOrWhiteSpace(d.ProtocolVersion));
        Assert.False(string.IsNullOrWhiteSpace(d.ServerName));
    }

    [Fact]
    public async Task Blocked_or_unreachable_probes_discover_nothing()
    {
        Assert.Null((await Prober(false).ProbeAsync(_url, 10, default)).Discovery);
        Assert.Null((await Prober(true).ProbeAsync("http://127.0.0.1:1/mcp", 5, default)).Discovery);
    }

    [Fact]
    public async Task Loopback_target_is_blocked_by_default_and_never_connected()
    {
        var r = await Prober(false).ProbeAsync(_url, 10, default);
        Assert.False(r.Healthy);
        Assert.Equal("blocked", r.Status);
    }

    [Fact]
    public async Task Unreachable_server_reports_unreachable_without_throwing()
    {
        var r = await Prober(true).ProbeAsync("http://127.0.0.1:1/mcp", 5, default);
        Assert.False(r.Healthy);
        Assert.Contains(r.Status, new[] { "unreachable", "timeout" });
    }
}

[Collection("planes")]
public class ServerHealthWorkerTests(PlanesFixture fx) : IAsyncLifetime
{
    private WebApplication _server = null!;
    private string _url = "";

    public async Task InitializeAsync()
    {
        var b = WebApplication.CreateBuilder();
        b.WebHost.UseKestrel(k => k.Listen(IPAddress.Loopback, 0));
        b.Services.AddMcpServer().WithHttpTransport(o => o.Stateless = true).WithTools<McpProberTests.EchoToolsHolder>().WithResources<McpProberTests.DocsHolder>().WithPrompts<McpProberTests.PromptsHolder>();
        _server = b.Build();
        _server.MapMcp("/mcp");
        await _server.StartAsync();
        _url = _server.Urls.First().Replace("[::1]", "127.0.0.1") + "/mcp";
    }
    public async Task DisposeAsync() { await _server.StopAsync(); await _server.DisposeAsync(); }

    private sealed class Factory(string cs) : Microsoft.EntityFrameworkCore.IDbContextFactory<UNIO.Runtime.Persistence.RuntimeDbContext>
    {
        public UNIO.Runtime.Persistence.RuntimeDbContext CreateDbContext() => new(UNIO.Runtime.Persistence.RuntimeDb.Options(cs));
    }

    private static UNIO.Runtime.Persistence.McpServerConfigRecord Cfg(Guid id, string? endpoint, bool enabled = true) => new()
    {
        ServerId = id, TenantId = Guid.NewGuid(), ConfigVersion = 1, Enabled = enabled, Name = "s", Transport = "StreamableHttp", HostingMode = "Remote",
        Environment = "Development", Endpoint = endpoint, ConnectTimeoutSeconds = 5, ReceivedAt = DateTimeOffset.UtcNow,
    };

    [Fact]
    public async Task Cycle_records_health_per_server_and_clears_rows_for_disabled_servers()
    {
        var good = Guid.NewGuid(); var blocked = Guid.NewGuid(); var disabled = Guid.NewGuid();
        await using (var db = fx.RuntimeAdminDb())
        {
            db.McpServerConfigs.AddRange(Cfg(good, _url), Cfg(blocked, "http://169.254.169.254/latest"), Cfg(disabled, _url, enabled: false));
            db.ServerHealth.Add(new UNIO.Runtime.Persistence.McpServerHealth { ServerId = disabled, TenantId = Guid.NewGuid(), Status = "healthy", CheckedAt = DateTimeOffset.UtcNow });
            await db.SaveChangesAsync();
        }
        // Loopback is allowed for the "good" server only because this test enables private networks; the metadata IP is link-local and is
        // therefore also permitted by that switch, so the blocked case is covered with the guard on in a second worker.
        var strict = new UNIO.Runtime.Gateway.ServerHealthWorker(new Factory(fx.AdminCs),
            new UNIO.Runtime.Gateway.McpProber(new UNIO.Runtime.Gateway.EndpointGuard(new UNIO.Runtime.Gateway.GatewayOptions())),
            Microsoft.Extensions.Options.Options.Create(new UNIO.Runtime.Gateway.GatewayOptions()), Microsoft.Extensions.Logging.Abstractions.NullLogger<UNIO.Runtime.Gateway.ServerHealthWorker>.Instance);
        await strict.RunOnceAsync(default);

        await using var read = fx.RuntimeAdminDb();
        var rows = read.ServerHealth.AsNoTracking().Where(h => h.ServerId == good || h.ServerId == blocked || h.ServerId == disabled).ToList();
        Assert.DoesNotContain(rows, r => r.ServerId == disabled);
        Assert.Equal("blocked", rows.Single(r => r.ServerId == blocked).Status);
        Assert.Equal("blocked", rows.Single(r => r.ServerId == good).Status); // loopback refused when private networks are off

        var open = new UNIO.Runtime.Gateway.ServerHealthWorker(new Factory(fx.AdminCs),
            new UNIO.Runtime.Gateway.McpProber(new UNIO.Runtime.Gateway.EndpointGuard(new UNIO.Runtime.Gateway.GatewayOptions { AllowPrivateNetworks = true })),
            Microsoft.Extensions.Options.Options.Create(new UNIO.Runtime.Gateway.GatewayOptions()), Microsoft.Extensions.Logging.Abstractions.NullLogger<UNIO.Runtime.Gateway.ServerHealthWorker>.Instance);
        await open.RunOnceAsync(default);
        await using var read2 = fx.RuntimeAdminDb();
        var g = await read2.ServerHealth.AsNoTracking().SingleAsync(h => h.ServerId == good);
        Assert.Equal(("healthy", 2), (g.Status, g.ToolCount));

        // Catalog is stored, queued once, and an unchanged re-probe does not queue it again.
        var cat = await read2.Catalogs.AsNoTracking().SingleAsync(c => c.ServerId == good);
        Assert.Contains("echo", cat.Tools); Assert.Contains("docs://readme", cat.Resources); Assert.Contains("summarize", cat.Prompts);
        Assert.False(await read2.Catalogs.AnyAsync(c => c.ServerId == blocked || c.ServerId == disabled));
        Task<int> Queued() => read2.Outbox.AsNoTracking().CountAsync(m => m.Type == "mcp-server.catalog" && m.TenantId == cat.TenantId);
        Assert.Equal(1, await Queued());
        await open.RunOnceAsync(default);
        Assert.Equal(1, await Queued());
    }
}
