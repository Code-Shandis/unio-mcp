using System.Net;
using System.Net.Sockets;

namespace UNIO.Runtime.Gateway;

public sealed class GatewayOptions
{
    public const string Section = "Gateway";
    /// <summary>Allow loopback/private/link-local targets. Off by default (SSRF protection); enable only for local development.</summary>
    public bool AllowPrivateNetworks { get; set; }
    public int ProbeIntervalSeconds { get; set; } = 30;
}

public sealed record GuardResult(bool Allowed, string? Reason, Uri? Uri, IPAddress? PinnedAddress)
{
    public static GuardResult Deny(string reason) => new(false, reason, null, null);
}

/// <summary>
/// SSRF guard for outbound MCP connections. Resolves the host ONCE and returns the address to connect to, so a later
/// DNS answer cannot redirect the connection to an internal address (DNS rebinding).
/// </summary>
public sealed class EndpointGuard(GatewayOptions options, Func<string, CancellationToken, Task<IPAddress[]>>? resolver = null)
{
    private readonly Func<string, CancellationToken, Task<IPAddress[]>> _resolve = resolver ?? ((h, ct) => Dns.GetHostAddressesAsync(h, ct));

    public async Task<GuardResult> CheckAsync(string? endpoint, CancellationToken ct)
    {
        if (!Uri.TryCreate(endpoint, UriKind.Absolute, out var uri)) return GuardResult.Deny("Endpoint is not an absolute URL.");
        if (uri.Scheme is not ("http" or "https")) return GuardResult.Deny("Only http and https endpoints are allowed.");
        if (!string.IsNullOrEmpty(uri.UserInfo)) return GuardResult.Deny("Credentials in the URL are not allowed.");

        IPAddress[] addresses;
        if (IPAddress.TryParse(uri.IdnHost, out var literal)) addresses = [literal];
        else
        {
            try { addresses = await _resolve(uri.IdnHost, ct); }
            catch (SocketException) { return GuardResult.Deny("Host could not be resolved."); }
            if (addresses.Length == 0) return GuardResult.Deny("Host could not be resolved.");
        }

        // Every resolved address must be acceptable: a mixed answer is how rebinding tricks slip through.
        if (!options.AllowPrivateNetworks && addresses.Any(IsInternal)) return GuardResult.Deny("Endpoint resolves to a private, loopback or link-local address.");
        return new GuardResult(true, null, uri, addresses[0]);
    }

    public static bool IsInternal(IPAddress ip)
    {
        if (ip.IsIPv4MappedToIPv6) ip = ip.MapToIPv4();
        if (IPAddress.IsLoopback(ip) || ip.Equals(IPAddress.Any) || ip.Equals(IPAddress.IPv6Any) || ip.Equals(IPAddress.None)) return true;
        if (ip.AddressFamily == AddressFamily.InterNetworkV6)
            return ip.IsIPv6LinkLocal || ip.IsIPv6SiteLocal || ip.IsIPv6Multicast || (ip.GetAddressBytes()[0] & 0xFE) == 0xFC; // fc00::/7 unique local
        var b = ip.GetAddressBytes();
        return b[0] == 10
            || (b[0] == 172 && b[1] is >= 16 and <= 31)
            || (b[0] == 192 && b[1] == 168)
            || (b[0] == 169 && b[1] == 254)          // link-local incl. cloud metadata 169.254.169.254
            || (b[0] == 100 && b[1] is >= 64 and <= 127) // CGNAT
            || b[0] == 0 || b[0] >= 224;
    }
}
