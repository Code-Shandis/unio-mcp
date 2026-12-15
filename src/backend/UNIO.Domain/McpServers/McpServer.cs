using UNIO.Domain.Common;
using UNIO.Shared;

namespace UNIO.Domain.McpServers;

public enum McpTransport { StreamableHttp = 1, Stdio = 2 }

/// <summary>
/// Remote: an externally hosted endpoint the platform can observe but never start or stop.
/// Supervised: a process the platform launches itself (STDIO) and may start/stop/restart.
/// </summary>
public enum McpHostingMode { Remote = 1, Supervised = 2 }

public enum McpEnvironment { Development = 1, Staging = 2, Production = 3 }

public enum McpServerStatus { Registered = 1, Connecting = 2, Ready = 3, Degraded = 4, Unreachable = 5, Disabled = 6 }

public sealed record McpServerRegistered(Guid ServerId, Guid TenantId, DateTimeOffset OccurredAt) : DomainEvent(OccurredAt);
public sealed record McpServerDisabled(Guid ServerId, Guid TenantId, DateTimeOffset OccurredAt) : DomainEvent(OccurredAt);
public sealed record McpServerEnabled(Guid ServerId, Guid TenantId, DateTimeOffset OccurredAt) : DomainEvent(OccurredAt);

public sealed class McpServer : AggregateRoot<Guid>, ITenantOwned
{
    public const int MaxNameLength = 120;

    private McpServer() { }

    public Guid TenantId { get; private set; }
    public string Name { get; private set; } = "";
    public string? Description { get; private set; }
    public McpTransport Transport { get; private set; }
    public McpHostingMode HostingMode { get; private set; }
    public McpEnvironment Environment { get; private set; }
    public McpServerStatus Status { get; private set; }
    public string? Group { get; private set; }

    /// <summary>HTTP transport only. Must pass the egress (SSRF) policy before it is persisted.</summary>
    public Uri? Endpoint { get; private set; }

    /// <summary>STDIO transport only.</summary>
    public string? Command { get; private set; }
    public IReadOnlyList<string> Arguments { get; private set; } = [];

    public IReadOnlyList<string> Tags { get; private set; } = [];
    public int ConnectTimeoutSeconds { get; private set; } = 15;
    public int MaxRetries { get; private set; } = 3;

    /// <summary>Monotonic per-server counter bumped on every change that runtime consumers must see. Used for idempotent, order-tolerant publication.</summary>
    public long ConfigVersion { get; private set; } = 1;

    /// <summary>Reference to a secret in the vault (never the secret value itself).</summary>
    public string? CredentialSecretRef { get; private set; }

    public static Result<McpServer> Register(
        TenantId tenantId, string name, string? description, McpTransport transport, McpHostingMode hosting,
        McpEnvironment environment, Uri? endpoint, string? command, IEnumerable<string>? arguments,
        string? group, IEnumerable<string>? tags, int connectTimeoutSeconds, int maxRetries,
        string? credentialSecretRef, DateTimeOffset now)
    {
        name = (name ?? "").Trim();
        if (name.Length is 0 or > MaxNameLength)
            return Error.Validation("mcp_server.name_invalid", $"Name is required and must be at most {MaxNameLength} characters.");

        if (connectTimeoutSeconds is < 1 or > 300)
            return Error.Validation("mcp_server.timeout_invalid", "Connect timeout must be between 1 and 300 seconds.");
        if (maxRetries is < 0 or > 10)
            return Error.Validation("mcp_server.retries_invalid", "Max retries must be between 0 and 10.");

        switch (transport)
        {
            case McpTransport.StreamableHttp:
                if (hosting != McpHostingMode.Remote)
                    return Error.Validation("mcp_server.hosting_invalid", "HTTP servers are remote endpoints; the platform cannot supervise them.");
                if (endpoint is null || !endpoint.IsAbsoluteUri || endpoint.Scheme is not ("http" or "https"))
                    return Error.Validation("mcp_server.endpoint_invalid", "An absolute http(s) endpoint is required.");
                if (!string.IsNullOrEmpty(endpoint.UserInfo))
                    return Error.Validation("mcp_server.endpoint_credentials", "Credentials must not be embedded in the endpoint URL; use a secret reference.");
                break;
            case McpTransport.Stdio:
                if (hosting != McpHostingMode.Supervised)
                    return Error.Validation("mcp_server.hosting_invalid", "STDIO servers must be supervised by the platform.");
                if (string.IsNullOrWhiteSpace(command))
                    return Error.Validation("mcp_server.command_required", "A command is required for STDIO servers.");
                break;
            default:
                return Error.Validation("mcp_server.transport_invalid", "Unknown transport.");
        }

        var server = new McpServer
        {
            Id = Guid.NewGuid(),
            TenantId = tenantId.Value,
            Name = name,
            Description = description?.Trim(),
            Transport = transport,
            HostingMode = hosting,
            Environment = environment,
            Status = McpServerStatus.Registered,
            Group = string.IsNullOrWhiteSpace(group) ? null : group.Trim(),
            Endpoint = transport == McpTransport.StreamableHttp ? endpoint : null,
            Command = transport == McpTransport.Stdio ? command!.Trim() : null,
            Arguments = (arguments ?? []).ToArray(),
            Tags = (tags ?? []).Select(t => t.Trim().ToLowerInvariant()).Where(t => t.Length > 0).Distinct().ToArray(),
            ConnectTimeoutSeconds = connectTimeoutSeconds,
            MaxRetries = maxRetries,
            CredentialSecretRef = credentialSecretRef,
            CreatedAt = now,
            UpdatedAt = now,
        };
        server.Raise(new McpServerRegistered(server.Id, server.TenantId, now));
        return server;
    }

    public Result Disable(DateTimeOffset now)
    {
        if (Status == McpServerStatus.Disabled) return Error.Conflict("mcp_server.already_disabled", "Server is already disabled.");
        Status = McpServerStatus.Disabled;
        ConfigVersion++;
        UpdatedAt = now;
        Raise(new McpServerDisabled(Id, TenantId, now));
        return Result.Success();
    }

    public Result Enable(DateTimeOffset now)
    {
        if (Status != McpServerStatus.Disabled) return Error.Conflict("mcp_server.not_disabled", "Server is not disabled.");
        Status = McpServerStatus.Registered;
        ConfigVersion++;
        UpdatedAt = now;
        Raise(new McpServerEnabled(Id, TenantId, now));
        return Result.Success();
    }

    /// <summary>Process lifecycle control is only meaningful for platform-supervised servers.</summary>
    public Result EnsureLifecycleControllable() =>
        HostingMode == McpHostingMode.Supervised
            ? Result.Success()
            : Error.Conflict("mcp_server.remote_not_controllable",
                "This is a remote endpoint. UNIO can observe it but cannot start, stop or restart it.");

    public void SoftDelete(DateTimeOffset now) { if (IsDeleted) return; DeletedAt = now; UpdatedAt = now; ConfigVersion++; }
}
