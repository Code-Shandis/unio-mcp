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
    public const string RuntimeExchange = "unio.runtime.events";   // Runtime -> Control (topic) — acks etc. (planned)
    public const string RuntimeDlx = "unio.runtime.dlx";           // dead-letter exchange for the runtime's queues

    public const string McpConfigQueue = "unio.runtime.mcp-config";
    public const string McpConfigDlq = "unio.runtime.mcp-config.dlq";

    public const int MaxDeliveryAttempts = 5;
}

public static class MessageTypes
{
    public const string McpServerConfig = "mcp-server.config";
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

public static class EnvelopeJson
{
    public static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web);
}
