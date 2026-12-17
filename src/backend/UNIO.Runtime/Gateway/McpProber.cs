using System.Net.Sockets;
using ModelContextProtocol.Client;
using UNIO.Contracts;
using UNIO.Runtime.Persistence;

namespace UNIO.Runtime.Gateway;

/// <summary>What a server offered when probed. Lists are capped and text truncated before leaving the gateway.</summary>
public sealed record Discovery(string? ProtocolVersion, string? ServerName, string? ServerVersion, IReadOnlyList<CatalogItem> Tools, IReadOnlyList<CatalogItem> Resources, IReadOnlyList<CatalogItem> Prompts);

public sealed record ProbeResult(bool Healthy, string Status, string? Error, int ToolCount, long LatencyMs, Discovery? Discovery = null);

/// <summary>
/// Connects to an MCP server with the official SDK over Streamable HTTP or STDIO, negotiates the protocol, and discovers
/// tools, resources and prompts. Credentials are resolved here, inside the runtime, and never leave it.
/// </summary>
public sealed class McpProber(EndpointGuard guard, GatewayOptions? options = null)
{
    /// <summary>Environment variable through which a STDIO server receives its credential.</summary>
    public const string CredentialEnvVar = "UNIO_MCP_CREDENTIAL";

    private readonly GatewayOptions _options = options ?? new GatewayOptions();
    private readonly SecretResolver _secrets = new(options ?? new GatewayOptions());

    /// <summary>Probe a server from its configuration: resolves the credential reference, then picks the transport.</summary>
    public async Task<ProbeResult> ProbeAsync(McpServerConfigRecord c, CancellationToken ct)
    {
        var started = Environment.TickCount64;
        string? secret = null;
        if (!string.IsNullOrWhiteSpace(c.CredentialSecretRef))
        {
            var r = await _secrets.ResolveAsync(c.TenantId, c.CredentialSecretRef, ct);
            if (!r.Ok) return new ProbeResult(false, "credential_error", r.Error, 0, Environment.TickCount64 - started);
            secret = r.Value;
        }
        return c.Transport == "Stdio"
            ? await ProbeStdioAsync(c.Command, c.Arguments, c.ConnectTimeoutSeconds, secret, ct)
            : await ProbeHttpAsync(c.Endpoint, c.ConnectTimeoutSeconds, secret, ct);
    }

    public Task<ProbeResult> ProbeAsync(string? endpoint, int timeoutSeconds, CancellationToken ct) => ProbeHttpAsync(endpoint, timeoutSeconds, null, ct);

    private async Task<ProbeResult> ProbeHttpAsync(string? endpoint, int timeoutSeconds, string? secret, CancellationToken ct)
    {
        var started = Environment.TickCount64;
        long Elapsed() => Environment.TickCount64 - started;

        var check = await guard.CheckAsync(endpoint, ct);
        if (!check.Allowed) return new ProbeResult(false, "blocked", check.Reason, 0, Elapsed());
        // A bearer token over plain http would be readable on the wire. Only allowed in the explicit local-development mode.
        if (secret is not null && check.Uri!.Scheme != Uri.UriSchemeHttps && !_options.AllowPrivateNetworks)
            return new ProbeResult(false, "blocked", "Credentials are only sent over https.", 0, Elapsed());

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(Math.Clamp(timeoutSeconds, 1, 60)));
        try
        {
            // Pin the socket to the address the guard validated; redirects are disabled so a 30x can neither reach an unvalidated host
            // nor carry the Authorization header to one.
            using var handler = new SocketsHttpHandler
            {
                AllowAutoRedirect = false,
                ConnectCallback = async (ctx, token) =>
                {
                    var socket = new Socket(SocketType.Stream, ProtocolType.Tcp) { NoDelay = true };
                    try { await socket.ConnectAsync(check.PinnedAddress!, ctx.DnsEndPoint.Port, token); return new NetworkStream(socket, ownsSocket: true); }
                    catch { socket.Dispose(); throw; }
                },
            };
            using var http = new HttpClient(handler, disposeHandler: false);
            var topts = new HttpClientTransportOptions { Endpoint = check.Uri!, TransportMode = HttpTransportMode.StreamableHttp };
            if (secret is not null) topts.AdditionalHeaders = new Dictionary<string, string> { ["Authorization"] = $"Bearer {secret}" };
            var transport = new HttpClientTransport(topts, http, ownsHttpClient: false);
            await using var client = await McpClient.CreateAsync(transport, cancellationToken: timeout.Token);
            return await DiscoverAsync(client, Elapsed, timeout.Token);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested) { return new ProbeResult(false, "timeout", "Connection timed out.", 0, Elapsed()); }
        catch (OperationCanceledException) { throw; }
        catch (Exception ex) { return Failure(ex, secret, Elapsed()); }
    }

    private async Task<ProbeResult> ProbeStdioAsync(string? command, IReadOnlyList<string> args, int timeoutSeconds, string? secret, CancellationToken ct)
    {
        var started = Environment.TickCount64;
        long Elapsed() => Environment.TickCount64 - started;

        if (!_options.StdioEnabled) return new ProbeResult(false, "blocked", "STDIO servers are disabled on this runtime.", 0, Elapsed());
        if (string.IsNullOrWhiteSpace(command) || !_options.StdioAllowedCommands.Contains(command, StringComparer.Ordinal))
            return new ProbeResult(false, "blocked", "This command is not on the runtime's STDIO allowlist.", 0, Elapsed());

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(Math.Clamp(timeoutSeconds, 1, 60)));
        try
        {
            var transport = new StdioClientTransport(StdioOptions(command, args, secret));
            await using var client = await McpClient.CreateAsync(transport, cancellationToken: timeout.Token);
            return await DiscoverAsync(client, Elapsed, timeout.Token);   // disposing the client ends the child process
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested) { return new ProbeResult(false, "timeout", "Process did not respond in time.", 0, Elapsed()); }
        catch (OperationCanceledException) { throw; }
        catch (Exception ex) { return Failure(ex, secret, Elapsed()); }
    }

    /// <summary>
    /// How a STDIO server is launched: no shell (arguments are passed as a list), an isolated working directory and a scrubbed
    /// environment — every variable of this process that is not explicitly inherited is removed, so a child never sees the
    /// runtime's connection strings or signing key. The credential, if any, is the only secret it receives.
    /// </summary>
    public StdioClientTransportOptions StdioOptions(string command, IReadOnlyList<string> args, string? secret) => new()
    {
        Name = "unio-stdio",
        Command = command,
        Arguments = args.ToList(),
        WorkingDirectory = _options.StdioWorkingDirectory ?? Path.GetTempPath(),
        EnvironmentVariables = BuildChildEnvironment(_options.StdioInheritEnvironment, secret),
        ShutdownTimeout = TimeSpan.FromSeconds(3),
    };

    /// <summary>Every current variable not on the inherit list is mapped to null (= removed from the child); the credential is added.</summary>
    public static Dictionary<string, string?> BuildChildEnvironment(IEnumerable<string> inherit, string? secret, System.Collections.IDictionary? current = null)
    {
        var keep = new HashSet<string>(inherit, OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal);
        var env = new Dictionary<string, string?>(OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal);
        foreach (var k in (current ?? Environment.GetEnvironmentVariables()).Keys.Cast<string>())
            if (!keep.Contains(k)) env[k] = null;
        if (secret is not null) env[CredentialEnvVar] = secret;
        return env;
    }

    private static async Task<ProbeResult> DiscoverAsync(McpClient client, Func<long> elapsed, CancellationToken ct)
    {
        var tools = await client.ListToolsAsync(cancellationToken: ct);
        // Resources and prompts are optional capabilities; only ask for what the server declared, and never fail the probe over them.
        var caps = client.ServerCapabilities;
        var resources = caps?.Resources is null ? [] : await TryListAsync(async () => (await client.ListResourcesAsync(cancellationToken: ct)).Select(r => new CatalogItem(r.Uri, r.Description ?? r.Name)).ToList());
        var prompts = caps?.Prompts is null ? [] : await TryListAsync(async () => (await client.ListPromptsAsync(cancellationToken: ct)).Select(p => new CatalogItem(p.Name, p.Description)).ToList());
        var discovery = new Discovery(Clip(client.NegotiatedProtocolVersion, 40), Clip(client.ServerInfo?.Name, 200), Clip(client.ServerInfo?.Version, 100),
            Cap(tools.Select(t => new CatalogItem(t.Name, t.Description))), Cap(resources), Cap(prompts));
        return new ProbeResult(true, "healthy", null, tools.Count, elapsed(), discovery);
    }

    private static ProbeResult Failure(Exception ex, string? secret, long elapsedMs)
    {
        // A server that rejects the credential is a different problem from one that is down.
        for (var e = ex; e is not null; e = e.InnerException)
            if (e is HttpRequestException { StatusCode: System.Net.HttpStatusCode.Unauthorized or System.Net.HttpStatusCode.Forbidden } h)
                return new ProbeResult(false, "unauthorized", $"The server rejected the credentials (HTTP {(int)h.StatusCode!}).", 0, elapsedMs);
        var msg = ex.Message;
        if (!string.IsNullOrEmpty(secret)) msg = msg.Replace(secret, "***", StringComparison.Ordinal);   // never echo a credential into health data
        return new ProbeResult(false, "unreachable", Truncate(msg), 0, elapsedMs);
    }

    private static async Task<List<CatalogItem>> TryListAsync(Func<Task<List<CatalogItem>>> list)
    {
        try { return await list(); } catch (Exception ex) when (ex is not OperationCanceledException) { return []; }
    }

    private static List<CatalogItem> Cap(IEnumerable<CatalogItem> items) =>
        items.Take(McpServerCatalogV1.MaxItems).Select(i => new CatalogItem(Clip(i.Name, 200)!, Clip(i.Description, 300))).ToList();

    private static string? Clip(string? s, int max) => s is null ? null : s.Length <= max ? s : s[..max];

    private static string Truncate(string s) => s.Length <= 300 ? s : s[..300];
}
