using System.Net.Sockets;
using ModelContextProtocol.Client;

namespace UNIO.Runtime.Gateway;

public sealed record ProbeResult(bool Healthy, string Status, string? Error, int ToolCount, long LatencyMs);

/// <summary>Connects to a Streamable HTTP MCP server with the official SDK, initializes, and lists tools.</summary>
public sealed class McpProber(EndpointGuard guard)
{
    public async Task<ProbeResult> ProbeAsync(string? endpoint, int timeoutSeconds, CancellationToken ct)
    {
        var started = Environment.TickCount64;
        long Elapsed() => Environment.TickCount64 - started;

        var check = await guard.CheckAsync(endpoint, ct);
        if (!check.Allowed) return new ProbeResult(false, "blocked", check.Reason, 0, Elapsed());

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(Math.Clamp(timeoutSeconds, 1, 60)));
        try
        {
            // Pin the socket to the address the guard validated; redirects are disabled so a 30x cannot reach an unvalidated host.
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
            var transport = new HttpClientTransport(new HttpClientTransportOptions { Endpoint = check.Uri!, TransportMode = HttpTransportMode.StreamableHttp }, http, ownsHttpClient: false);
            await using var client = await McpClient.CreateAsync(transport, cancellationToken: timeout.Token);
            var tools = await client.ListToolsAsync(cancellationToken: timeout.Token);
            return new ProbeResult(true, "healthy", null, tools.Count, Elapsed());
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested) { return new ProbeResult(false, "timeout", "Connection timed out.", 0, Elapsed()); }
        catch (OperationCanceledException) { throw; }
        catch (Exception ex) { return new ProbeResult(false, "unreachable", Truncate(ex.Message), 0, Elapsed()); }
    }

    private static string Truncate(string s) => s.Length <= 300 ? s : s[..300];
}
