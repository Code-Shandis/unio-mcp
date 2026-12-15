using System.Net;
using System.Net.Sockets;
using Microsoft.Extensions.Options;
using UNIO.Application.Abstractions;
using UNIO.Shared;

namespace UNIO.Infrastructure.Security;

public sealed class EgressOptions
{
    public const string Section = "Egress";
    /// <summary>Development convenience only. Must be false in production.</summary>
    public bool AllowPrivateNetworks { get; set; }
    /// <summary>Hosts explicitly trusted even if they resolve to private ranges (e.g. in-cluster MCP services).</summary>
    public string[] AllowedHosts { get; set; } = [];
    public int[] AllowedPorts { get; set; } = [];
}

public static class IpPolicy
{
    /// <summary>True for loopback, private, link-local, CGNAT, multicast, metadata and other non-public ranges.</summary>
    public static bool IsNonPublic(IPAddress ip)
    {
        if (ip.IsIPv4MappedToIPv6) ip = ip.MapToIPv4();
        if (IPAddress.IsLoopback(ip) || ip.Equals(IPAddress.Any) || ip.Equals(IPAddress.IPv6Any)) return true;

        if (ip.AddressFamily == AddressFamily.InterNetwork)
        {
            var b = ip.GetAddressBytes();
            return b[0] == 10
                || b[0] == 0
                || (b[0] == 172 && b[1] is >= 16 and <= 31)
                || (b[0] == 192 && b[1] == 168)
                || (b[0] == 169 && b[1] == 254)            // link-local + cloud metadata (169.254.169.254)
                || (b[0] == 100 && b[1] is >= 64 and <= 127) // CGNAT
                || (b[0] == 192 && b[1] == 0 && b[2] == 0)
                || (b[0] == 198 && b[1] is 18 or 19)
                || b[0] >= 224;                              // multicast + reserved + broadcast
        }

        if (ip.AddressFamily == AddressFamily.InterNetworkV6)
        {
            var b = ip.GetAddressBytes();
            return ip.IsIPv6LinkLocal || ip.IsIPv6SiteLocal || ip.IsIPv6Multicast
                || (b[0] & 0xFE) == 0xFC; // unique local fc00::/7
        }
        return true;
    }
}

internal sealed class EgressGuard(IOptions<EgressOptions> options) : IEndpointGuard
{
    public async Task<Result> ValidateAsync(Uri endpoint, CancellationToken ct)
    {
        var o = options.Value;
        if (endpoint.Scheme is not ("http" or "https"))
            return Error.Validation("egress.scheme", "Only http and https endpoints are allowed.");
        if (!string.IsNullOrEmpty(endpoint.UserInfo))
            return Error.Validation("egress.userinfo", "Credentials in the URL are not allowed.");
        if (o.AllowedPorts.Length > 0 && !o.AllowedPorts.Contains(endpoint.Port))
            return Error.Validation("egress.port", $"Port {endpoint.Port} is not allowed.");

        var trusted = o.AllowedHosts.Contains(endpoint.Host, StringComparer.OrdinalIgnoreCase);
        if (trusted || o.AllowPrivateNetworks) return Result.Success();

        IPAddress[] addresses;
        if (IPAddress.TryParse(endpoint.Host.Trim('[', ']'), out var literal)) addresses = [literal];
        else
        {
            try { addresses = await Dns.GetHostAddressesAsync(endpoint.DnsSafeHost, ct); }
            catch (SocketException) { return Error.Validation("egress.unresolvable", "Host could not be resolved."); }
        }

        if (addresses.Length == 0 || addresses.Any(IpPolicy.IsNonPublic))
            return Error.Validation("egress.blocked", "Endpoint resolves to a non-public address and is blocked by egress policy.");

        // NOTE: registration-time validation only. Connection time MUST re-resolve and pin the validated IP
        // (anti DNS-rebinding); that is implemented by the MCP transport adapter in Phase 3.
        return Result.Success();
    }
}
