using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using ModelContextProtocol.Client;
using ModelContextProtocol.Server;
using UNIO.Contracts;
using UNIO.Runtime.Gateway;
using UNIO.Runtime.Persistence;

namespace UNIO.Planes.Tests;

public sealed class SecretResolverTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "unio-secrets-" + Guid.NewGuid().ToString("N"));
    private static readonly Guid TenantA = Guid.NewGuid(), TenantB = Guid.NewGuid();
    public SecretResolverTests() => Directory.CreateDirectory(_dir);
    public void Dispose() { try { Directory.Delete(_dir, true); } catch { } }

    private SecretResolver Resolver(Dictionary<string, string>? env = null) =>
        new(new GatewayOptions { SecretsDirectory = _dir }, name => env is not null && env.TryGetValue(name, out var v) ? v : Environment.GetEnvironmentVariable(name));

    [Fact]
    public async Task Env_reference_resolves_only_the_variable_provisioned_for_that_tenant()
    {
        var r = Resolver(new() { [SecretResolver.EnvVarFor(TenantA, "API_TOKEN")] = " s3cret\n" });
        var ok = await r.ResolveAsync(TenantA, "env:API_TOKEN", default);
        Assert.True(ok.Ok); Assert.Equal("s3cret", ok.Value);

        var other = await r.ResolveAsync(TenantB, "env:API_TOKEN", default);   // same name, different tenant
        Assert.False(other.Ok); Assert.Null(other.Value);
    }

    [Theory]
    [InlineData("env:PATH")]
    [InlineData("env:ConnectionStrings__Runtime")]
    [InlineData("env:Messaging__SigningKey")]
    public async Task A_tenant_cannot_name_an_arbitrary_runtime_environment_variable(string reference)
    {
        // These exist in (or are plausible for) the runtime's own environment; only the tenant-namespaced UNIO_SECRET_ prefix is reachable.
        var r = Resolver(new() { ["PATH"] = "x", ["ConnectionStrings__Runtime"] = "Host=db;Password=hunter2", ["Messaging__SigningKey"] = "key" });
        var res = await r.ResolveAsync(TenantA, reference, default);
        Assert.False(res.Ok);
        Assert.DoesNotContain("hunter2", res.Error ?? "");
    }

    [Fact]
    public async Task File_reference_reads_from_the_tenant_directory_and_trims()
    {
        Directory.CreateDirectory(Path.Combine(_dir, TenantA.ToString("N")));
        await File.WriteAllTextAsync(Path.Combine(_dir, TenantA.ToString("N"), "gh-token"), "ghp_abc\n");
        var ok = await Resolver().ResolveAsync(TenantA, "file:gh-token", default);
        Assert.True(ok.Ok); Assert.Equal("ghp_abc", ok.Value);
        Assert.False((await Resolver().ResolveAsync(TenantB, "file:gh-token", default)).Ok);   // tenant B has no such file
    }

    [Theory]
    [InlineData("file:../secret")]
    [InlineData("file:..")]
    [InlineData("file:a/b")]
    [InlineData("file:a\\b")]
    [InlineData("file:/etc/passwd")]
    [InlineData("file:")]
    [InlineData("sk-live-1234567890")]
    [InlineData("vault:secret/x")]
    [InlineData("")]
    [InlineData(null)]
    public async Task Malformed_or_traversing_references_are_refused(string? reference)
    {
        File.WriteAllText(Path.Combine(_dir, "secret"), "outside-the-tenant-directory");
        var res = await Resolver().ResolveAsync(TenantA, reference, default);
        Assert.False(res.Ok);
        Assert.Null(res.Value);
    }

    [Fact]
    public async Task Empty_and_oversized_secret_files_are_refused()
    {
        var d = Path.Combine(_dir, TenantA.ToString("N")); Directory.CreateDirectory(d);
        await File.WriteAllTextAsync(Path.Combine(d, "empty"), "  \n");
        await File.WriteAllTextAsync(Path.Combine(d, "big"), new string('x', 9000));
        Assert.False((await Resolver().ResolveAsync(TenantA, "file:empty", default)).Ok);
        Assert.False((await Resolver().ResolveAsync(TenantA, "file:big", default)).Ok);
    }
}

public sealed class McpCredentialTests : IAsyncLifetime
{
    private const string Token = "tok-123";
    private WebApplication _server = null!;
    private string _url = "";
    private static readonly Guid Tenant = Guid.NewGuid();

    public async Task InitializeAsync()
    {
        var b = WebApplication.CreateBuilder();
        b.WebHost.UseKestrel(k => k.Listen(IPAddress.Loopback, 0));
        b.Services.AddMcpServer().WithHttpTransport(o => o.Stateless = true).WithTools<McpProberTests.EchoToolsHolder>();
        _server = b.Build();
        _server.Use(async (ctx, next) =>
        {
            if (ctx.Request.Headers.Authorization != $"Bearer {Token}") { ctx.Response.StatusCode = 401; return; }
            await next();
        });
        _server.MapMcp("/mcp");
        await _server.StartAsync();
        _url = _server.Urls.First().Replace("[::1]", "127.0.0.1") + "/mcp";
    }
    public async Task DisposeAsync() { await _server.StopAsync(); await _server.DisposeAsync(); }

    private static McpProber Prober(GatewayOptions o, Func<string, CancellationToken, Task<IPAddress[]>>? resolver = null) => new(new EndpointGuard(o, resolver), o);

    private McpServerConfigRecord Cfg(string? secretRef, string? endpoint = null) => new()
    {
        ServerId = Guid.NewGuid(), TenantId = Tenant, ConfigVersion = 1, Enabled = true, Name = "s", Transport = "StreamableHttp", HostingMode = "Remote",
        Environment = "Development", Endpoint = endpoint ?? _url, ConnectTimeoutSeconds = 10, CredentialSecretRef = secretRef,
    };

    private static void SetSecret(string name, string value) => Environment.SetEnvironmentVariable(SecretResolver.EnvVarFor(Tenant, name), value);

    [Fact]
    public async Task Without_a_credential_a_protected_server_is_reported_unauthorized_not_unreachable()
    {
        var r = await Prober(new GatewayOptions { AllowPrivateNetworks = true }).ProbeAsync(Cfg(null), default);
        Assert.Equal("unauthorized", r.Status);
        Assert.False(r.Healthy);
    }

    [Fact]
    public async Task The_resolved_credential_is_sent_as_a_bearer_token_and_discovery_works()
    {
        SetSecret("GOOD", Token);
        var r = await Prober(new GatewayOptions { AllowPrivateNetworks = true }).ProbeAsync(Cfg("env:GOOD"), default);
        Assert.True(r.Healthy, r.Error);
        Assert.Equal(2, r.ToolCount);
    }

    [Fact]
    public async Task A_wrong_credential_is_unauthorized_and_never_appears_in_the_result()
    {
        SetSecret("BAD", "wrong-secret-value");
        var r = await Prober(new GatewayOptions { AllowPrivateNetworks = true }).ProbeAsync(Cfg("env:BAD"), default);
        Assert.Equal("unauthorized", r.Status);
        Assert.DoesNotContain("wrong-secret-value", r.Error ?? "");
    }

    [Fact]
    public async Task An_unresolvable_reference_is_a_credential_error_and_no_connection_is_attempted()
    {
        var r = await Prober(new GatewayOptions { AllowPrivateNetworks = true }).ProbeAsync(Cfg("env:NOT_PROVISIONED"), default);
        Assert.Equal("credential_error", r.Status);
        Assert.Contains("env:NOT_PROVISIONED", r.Error);
    }

    [Fact]
    public async Task Credentials_are_never_sent_over_plain_http_to_a_public_host()
    {
        SetSecret("PUBLIC", Token);
        // example.test resolves to a public address, so the SSRF guard passes; the https-only rule is what must stop the credential.
        var p = Prober(new GatewayOptions(), (_, _) => Task.FromResult(new[] { IPAddress.Parse("8.8.8.8") }));
        var r = await p.ProbeAsync(Cfg("env:PUBLIC", "http://example.test/mcp"), default);
        Assert.Equal("blocked", r.Status);
        Assert.Contains("https", r.Error);
    }
}

[Collection("planes")]
public sealed class ControlCredentialValidationTests(PlanesFixture fx)
{
    [Theory]
    [InlineData("sk-live-abc123def456", HttpStatusCode.BadRequest)]
    [InlineData("ghp_realLookingToken", HttpStatusCode.BadRequest)]
    [InlineData("env:GITHUB_TOKEN", HttpStatusCode.Created)]
    [InlineData("file:github-token", HttpStatusCode.Created)]
    public async Task Control_stores_only_secret_references_never_secret_values(string value, HttpStatusCode expected)
    {
        using var api = fx.StartControlApi();
        using var c = api.ClientFor(Guid.NewGuid());
        var res = await c.PostAsJsonAsync("/api/v1/mcp-servers", new { name = "cred-" + Guid.NewGuid().ToString("N")[..6], transport = "StreamableHttp", environment = "Development", endpoint = "https://8.8.8.8/mcp", credentialSecretRef = value });
        Assert.Equal(expected, res.StatusCode);
    }
}

public sealed class StdioGatewayTests
{
    private static readonly string ServerDll = Path.Combine(AppContext.BaseDirectory, "UNIO.TestMcpServer.dll");
    private static GatewayOptions Enabled(params string[] allowed) => new() { StdioEnabled = true, StdioAllowedCommands = allowed };
    private static McpProber Prober(GatewayOptions o) => new(new EndpointGuard(o), o);

    private static McpServerConfigRecord Cfg(string? command, params string[] args) => new()
    {
        ServerId = Guid.NewGuid(), TenantId = Guid.NewGuid(), ConfigVersion = 1, Enabled = true, Name = "stdio", Transport = "Stdio", HostingMode = "Supervised",
        Environment = "Development", Command = command, Arguments = args, ConnectTimeoutSeconds = 30,
    };

    [Fact]
    public void Test_server_binary_is_present_next_to_the_tests() => Assert.True(File.Exists(ServerDll), ServerDll);

    [Fact]
    public async Task Stdio_is_blocked_unless_the_runtime_enables_it()
    {
        var r = await Prober(new GatewayOptions { StdioAllowedCommands = ["dotnet"] }).ProbeAsync(Cfg("dotnet", ServerDll), default);
        Assert.Equal("blocked", r.Status);
        Assert.Contains("disabled", r.Error);
    }

    [Theory]
    [InlineData("bash")]
    [InlineData("sh")]
    [InlineData("DOTNET")]            // exact match only
    [InlineData("/usr/bin/dotnet")]   // a different path is a different command
    [InlineData("")]
    public async Task Only_commands_on_the_allowlist_are_ever_started(string command)
    {
        var r = await Prober(Enabled("dotnet")).ProbeAsync(Cfg(command, ServerDll), default);
        Assert.Equal("blocked", r.Status);
        Assert.Contains("allowlist", r.Error);
    }

    [Fact]
    public async Task An_allowlisted_stdio_server_is_started_probed_and_its_tools_discovered()
    {
        var r = await Prober(Enabled("dotnet")).ProbeAsync(Cfg("dotnet", ServerDll), default);
        Assert.True(r.Healthy, r.Error);
        Assert.Equal(["echo", "env"], r.Discovery!.Tools.Select(t => t.Name).Order().ToArray());
        Assert.False(string.IsNullOrWhiteSpace(r.Discovery.ProtocolVersion));
    }

    [Fact]
    public async Task A_command_that_cannot_start_is_reported_unreachable_not_thrown()
    {
        var r = await Prober(Enabled("definitely-not-a-real-binary")).ProbeAsync(Cfg("definitely-not-a-real-binary"), default);
        Assert.Equal("unreachable", r.Status);
    }

    [Fact]
    public void Child_environment_removes_everything_not_inherited_and_adds_only_the_credential()
    {
        var current = new System.Collections.Hashtable { ["PATH"] = "p", ["ConnectionStrings__Runtime"] = "secret", ["Messaging__SigningKey"] = "k", ["HOME"] = "h" };
        var env = McpProber.BuildChildEnvironment(["PATH", "HOME"], "tok", current);
        Assert.Null(env["ConnectionStrings__Runtime"]); Assert.Null(env["Messaging__SigningKey"]);   // null = removed from the child
        Assert.False(env.ContainsKey("PATH")); Assert.False(env.ContainsKey("HOME"));                  // inherited untouched
        Assert.Equal("tok", env[McpProber.CredentialEnvVar]);
        Assert.DoesNotContain(McpProber.CredentialEnvVar, McpProber.BuildChildEnvironment(["PATH"], null, current).Keys);
    }

    [Fact]
    public async Task A_real_child_process_sees_the_credential_but_none_of_the_runtimes_other_environment()
    {
        Environment.SetEnvironmentVariable("UNIO_TEST_LEAK", "runtime-secret");
        try
        {
            var prober = Prober(Enabled("dotnet"));
            var transport = new StdioClientTransport(prober.StdioOptions("dotnet", [ServerDll], "the-credential"));
            await using var client = await McpClient.CreateAsync(transport);
            async Task<string> Env(string name) =>
                ((ModelContextProtocol.Protocol.TextContentBlock)(await client.CallToolAsync("env", new Dictionary<string, object?> { ["name"] = name })).Content[0]).Text;

            Assert.Equal("the-credential", await Env(McpProber.CredentialEnvVar));
            Assert.Equal("<unset>", await Env("UNIO_TEST_LEAK"));
        }
        finally { Environment.SetEnvironmentVariable("UNIO_TEST_LEAK", null); }
    }
}
