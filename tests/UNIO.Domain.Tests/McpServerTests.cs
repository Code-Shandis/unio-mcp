using UNIO.Domain.Common;
using UNIO.Domain.McpServers;

namespace UNIO.Domain.Tests;

public class McpServerTests
{
    private static readonly DateTimeOffset Now = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
    private static readonly TenantId Tenant = TenantId.New();

    private static UNIO.Shared.Result<McpServer> Http(string name = "docs", string url = "https://mcp.example.com/mcp", McpHostingMode hosting = McpHostingMode.Remote) =>
        McpServer.Register(Tenant, name, null, McpTransport.StreamableHttp, hosting, McpEnvironment.Development,
            new Uri(url), null, null, null, null, 15, 3, null, Now);

    [Fact]
    public void Registers_remote_http_server_and_raises_event()
    {
        var r = Http("  Docs  ");
        Assert.True(r.IsSuccess);
        Assert.Equal("Docs", r.Value.Name);
        Assert.Equal(Tenant.Value, r.Value.TenantId);
        Assert.Equal(McpServerStatus.Registered, r.Value.Status);
        Assert.Single(r.Value.DomainEvents, e => e is McpServerRegistered);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Rejects_blank_name(string name) => Assert.Equal("mcp_server.name_invalid", Http(name).Error!.Code);

    [Fact]
    public void Rejects_name_longer_than_limit() =>
        Assert.True(Http(new string('x', McpServer.MaxNameLength + 1)).IsFailure);

    [Fact]
    public void Http_transport_cannot_be_supervised() =>
        Assert.Equal("mcp_server.hosting_invalid", Http(hosting: McpHostingMode.Supervised).Error!.Code);

    [Fact]
    public void Rejects_credentials_embedded_in_endpoint() =>
        Assert.Equal("mcp_server.endpoint_credentials", Http(url: "https://user:pw@mcp.example.com/").Error!.Code);

    [Fact]
    public void Rejects_non_http_scheme() =>
        Assert.Equal("mcp_server.endpoint_invalid", Http(url: "file:///etc/passwd").Error!.Code);

    [Fact]
    public void Stdio_requires_command_and_supervision()
    {
        var noCmd = McpServer.Register(Tenant, "local", null, McpTransport.Stdio, McpHostingMode.Supervised, McpEnvironment.Development, null, " ", null, null, null, 15, 3, null, Now);
        Assert.Equal("mcp_server.command_required", noCmd.Error!.Code);

        var remote = McpServer.Register(Tenant, "local", null, McpTransport.Stdio, McpHostingMode.Remote, McpEnvironment.Development, null, "npx", null, null, null, 15, 3, null, Now);
        Assert.Equal("mcp_server.hosting_invalid", remote.Error!.Code);
    }

    [Fact]
    public void Remote_servers_cannot_be_lifecycle_controlled_but_supervised_can()
    {
        Assert.Equal("mcp_server.remote_not_controllable", Http().Value.EnsureLifecycleControllable().Error!.Code);
        var stdio = McpServer.Register(Tenant, "local", null, McpTransport.Stdio, McpHostingMode.Supervised, McpEnvironment.Development, null, "npx", ["-y", "srv"], null, null, 15, 3, null, Now);
        Assert.True(stdio.Value.EnsureLifecycleControllable().IsSuccess);
        Assert.Equal(["-y", "srv"], stdio.Value.Arguments);
    }

    [Fact]
    public void Tags_are_normalised_and_deduplicated()
    {
        var r = McpServer.Register(Tenant, "t", null, McpTransport.StreamableHttp, McpHostingMode.Remote, McpEnvironment.Production,
            new Uri("https://a.example.com"), null, null, "g", [" Prod ", "prod", "", "AI"], 15, 3, null, Now);
        Assert.Equal(["prod", "ai"], r.Value.Tags);
    }

    [Theory]
    [InlineData(0, 3)]
    [InlineData(301, 3)]
    [InlineData(15, -1)]
    [InlineData(15, 11)]
    public void Rejects_out_of_range_timeout_or_retries(int timeout, int retries)
    {
        var r = McpServer.Register(Tenant, "t", null, McpTransport.StreamableHttp, McpHostingMode.Remote, McpEnvironment.Production,
            new Uri("https://a.example.com"), null, null, null, null, timeout, retries, null, Now);
        Assert.True(r.IsFailure);
    }

    [Fact]
    public void Disable_and_enable_follow_state_rules()
    {
        var s = Http().Value;
        Assert.Equal("mcp_server.not_disabled", s.Enable(Now).Error!.Code);
        Assert.True(s.Disable(Now).IsSuccess);
        Assert.Equal(McpServerStatus.Disabled, s.Status);
        Assert.Equal("mcp_server.already_disabled", s.Disable(Now).Error!.Code);
        Assert.True(s.Enable(Now).IsSuccess);
        Assert.Equal(McpServerStatus.Registered, s.Status);
    }
}
