namespace UNIO.Infrastructure.Messaging;

/// <summary>Control-plane read model: the latest configuration version each server's runtime has acknowledged. Tenant-scoped (RLS).</summary>
public sealed class RuntimeServerState
{
    public Guid ServerId { get; set; }
    public Guid TenantId { get; set; }
    public long AckedConfigVersion { get; set; }
    public string Outcome { get; set; } = "";
    public Guid RuntimeInstanceId { get; set; }
    public DateTimeOffset AckedAt { get; set; }
}

/// <summary>A registered runtime worker. Platform-level (no tenant): populated from signed status messages, last-seen uses Control's clock.</summary>
public sealed class RuntimeWorker
{
    public Guid InstanceId { get; set; }
    public string Role { get; set; } = "";
    public string BuildVersion { get; set; } = "";
    public DateTimeOffset StartedAt { get; set; }
    public DateTimeOffset ReportedAt { get; set; }
    public DateTimeOffset LastSeenAt { get; set; }
    public bool BrokerConnected { get; set; }
    public int ConfiguredServers { get; set; }
}

/// <summary>Consumer-side dedupe ledger for runtime events (Control inbox).</summary>
public sealed class ControlInboxMessage
{
    public Guid MessageId { get; set; }
    public string Type { get; set; } = "";
    public DateTimeOffset ProcessedAt { get; set; }
}

/// <summary>Control-plane read model of what a server offers, as discovered by the runtime. Tenant-scoped (RLS).</summary>
public sealed class RuntimeServerCatalog
{
    public Guid ServerId { get; set; }
    public Guid TenantId { get; set; }
    public long ConfigVersion { get; set; }
    public string? ProtocolVersion { get; set; }
    public string? ServerName { get; set; }
    public string? ServerVersion { get; set; }
    public string Tools { get; set; } = "[]";       // jsonb
    public string Resources { get; set; } = "[]";   // jsonb
    public string Prompts { get; set; } = "[]";     // jsonb
    public DateTimeOffset DiscoveredAt { get; set; }
    public DateTimeOffset ReceivedAt { get; set; }
}

/// <summary>Control-plane read model of the latest connectivity probe reported by the runtime. Tenant-scoped (RLS).</summary>
public sealed class RuntimeServerHealth
{
    public Guid ServerId { get; set; }
    public Guid TenantId { get; set; }
    public long ConfigVersion { get; set; }
    public string Status { get; set; } = "";
    public string? Error { get; set; }
    public int ToolCount { get; set; }
    public long LatencyMs { get; set; }
    public DateTimeOffset CheckedAt { get; set; }
    public DateTimeOffset ReceivedAt { get; set; }
}
