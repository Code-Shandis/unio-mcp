using System.Text.Json;

namespace UNIO.Contracts;

/// <summary>
/// The ONLY thing the Control and Runtime planes share. Wire contracts are versioned (type + version + routing key),
/// additive-only within a version, and carry no references to either plane's domain model.
/// </summary>
public sealed record MessageEnvelope(
    Guid MessageId,
    string Type,
    int Version,
    Guid TenantId,
    string CorrelationId,
    string? TraceParent,
    DateTimeOffset OccurredAt,
    JsonElement Payload);

public static class Topology
{
    public const string ControlExchange = "unio.control.events";   // Control -> Runtime (topic)
    public const string RuntimeExchange = "unio.runtime.events";   // Runtime -> Control (topic): config acks, worker status
    public const string RuntimeDlx = "unio.runtime.dlx";           // dead-letter exchange for the runtime's queues

    public const string McpConfigQueue = "unio.runtime.mcp-config";
    public const string McpConfigDlq = "unio.runtime.mcp-config.dlq";

    // Runtime -> Control. Owned by Control (it consumes), mirrored dead-letter topology.
    public const string ControlDlx = "unio.control.dlx";
    public const string RuntimeEventsQueue = "unio.control.runtime-events";
    public const string RuntimeEventsDlq = "unio.control.runtime-events.dlq";

    public const int MaxDeliveryAttempts = 5;
}

public static class MessageTypes
{
    public const string McpServerConfig = "mcp-server.config";
    public const string McpServerConfigAck = "mcp-server.config-ack";
    public const string WorkerStatus = "runtime.worker-status";
    public const string McpServerHealth = "mcp-server.health";
    public const string McpServerCatalog = "mcp-server.catalog";
    public static string RoutingKey(string type, int version) => $"{type}.v{version}";
}

/// <summary>Full configuration snapshot (not a delta) so consumers are idempotent and order-tolerant via ConfigVersion.</summary>
public sealed record McpServerConfigV1(
    Guid ServerId,
    Guid TenantId,
    long ConfigVersion,
    bool Removed,
    bool Enabled,
    string Name,
    string Transport,
    string HostingMode,
    string Environment,
    string? Endpoint,
    string? Command,
    string[] Arguments,
    int ConnectTimeoutSeconds,
    int MaxRetries,
    string? CredentialSecretRef)
{
    public const int Version = 1;
}

/// <summary>Runtime -> Control: "I hold at least this configuration version for this server." Carries the version the runtime ACTUALLY holds.</summary>
public sealed record McpServerConfigAckV1(Guid ServerId, Guid TenantId, long ConfigVersion, string Outcome, Guid RuntimeInstanceId, DateTimeOffset AckedAt)
{
    public const int Version = 1;
    public const string Applied = "applied";
    public const string Stale = "stale";
}

/// <summary>Runtime -> Control: periodic liveness/registration of a runtime worker. Platform-level (not tenant-scoped).</summary>
public sealed record WorkerStatusV1(Guid InstanceId, string Role, string BuildVersion, DateTimeOffset StartedAt, DateTimeOffset ReportedAt, bool BrokerConnected, int ConfiguredServers)
{
    public const int Version = 1;
}

/// <summary>Runtime -> Control: result of the latest connectivity probe. Sent on change and as a periodic heartbeat; latest CheckedAt wins.</summary>
public sealed record McpServerHealthV1(Guid ServerId, Guid TenantId, long ConfigVersion, string Status, string? Error, int ToolCount, long LatencyMs, DateTimeOffset CheckedAt)
{
    public const int Version = 1;
}

/// <summary>One discovered tool, resource or prompt. Name is the tool/prompt name or the resource URI.</summary>
public sealed record CatalogItem(string Name, string? Description);

/// <summary>
/// Runtime -> Control: what a server offers (tools, resources, prompts) and the protocol it negotiated. Sent when the catalog changes
/// and at least hourly; latest DiscoveredAt wins. Lists are capped by the sender.
/// </summary>
public sealed record McpServerCatalogV1(Guid ServerId, Guid TenantId, long ConfigVersion, string? ProtocolVersion, string? ServerName, string? ServerVersion,
    IReadOnlyList<CatalogItem> Tools, IReadOnlyList<CatalogItem> Resources, IReadOnlyList<CatalogItem> Prompts, DateTimeOffset DiscoveredAt)
{
    public const int Version = 1;
    public const int MaxItems = 200;
}

public static class EnvelopeJson
{
    public static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web);
}
