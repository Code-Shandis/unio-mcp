using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;

namespace UNIO.Runtime.Persistence;

/// <summary>Runtime-plane read model of configuration published by the Control plane. Written ONLY by the runtime consumer.</summary>
public sealed class McpServerConfigRecord
{
    public Guid ServerId { get; set; }
    public Guid TenantId { get; set; }
    public long ConfigVersion { get; set; }
    public bool Removed { get; set; }
    public bool Enabled { get; set; }
    public string Name { get; set; } = "";
    public string Transport { get; set; } = "";
    public string HostingMode { get; set; } = "";
    public string Environment { get; set; } = "";
    public string? Endpoint { get; set; }
    public string? Command { get; set; }
    public IReadOnlyList<string> Arguments { get; set; } = [];
    public int ConnectTimeoutSeconds { get; set; }
    public int MaxRetries { get; set; }
    public string? CredentialSecretRef { get; set; }
    public DateTimeOffset ReceivedAt { get; set; }
}

public sealed class McpServerHealth
{
    public Guid ServerId { get; set; }
    public Guid TenantId { get; set; }
    public long ConfigVersion { get; set; }
    public string Status { get; set; } = "";
    public string? Error { get; set; }
    public int ToolCount { get; set; }
    public long LatencyMs { get; set; }
    public DateTimeOffset CheckedAt { get; set; }
    public DateTimeOffset? ReportedAt { get; set; }
}

/// <summary>Latest discovered tools/resources/prompts per server. Kept across failed probes so the last known catalog stays available.</summary>
public sealed class McpServerCatalog
{
    public Guid ServerId { get; set; }
    public Guid TenantId { get; set; }
    public long ConfigVersion { get; set; }
    public string ContentHash { get; set; } = "";
    public string? ProtocolVersion { get; set; }
    public string? ServerName { get; set; }
    public string? ServerVersion { get; set; }
    public string Tools { get; set; } = "[]";       // jsonb
    public string Resources { get; set; } = "[]";   // jsonb
    public string Prompts { get; set; } = "[]";     // jsonb
    public DateTimeOffset DiscoveredAt { get; set; }
    public DateTimeOffset? ReportedAt { get; set; }
}

public sealed class InboxMessage
{
    public Guid MessageId { get; set; }
    public string Type { get; set; } = "";
    public DateTimeOffset ProcessedAt { get; set; }
}

/// <summary>Runtime-plane transactional outbox (acks to Control). Same pattern as the Control outbox, in the runtime's own schema.</summary>
public sealed class RuntimeOutboxMessage
{
    public Guid Id { get; set; }
    public Guid TenantId { get; set; }
    public string Type { get; set; } = "";
    public int Version { get; set; }
    public string RoutingKey { get; set; } = "";
    public string Payload { get; set; } = "";
    public string CorrelationId { get; set; } = "";
    public DateTimeOffset OccurredAt { get; set; }
    public DateTimeOffset? PublishedAt { get; set; }
    public int Attempts { get; set; }
    public string? LastError { get; set; }
}

public sealed class RuntimeDbContext(DbContextOptions<RuntimeDbContext> options) : DbContext(options)
{
    public const string Schema = "runtime";
    public DbSet<McpServerConfigRecord> McpServerConfigs => Set<McpServerConfigRecord>();
    public DbSet<InboxMessage> Inbox => Set<InboxMessage>();
    public DbSet<McpServerHealth> ServerHealth => Set<McpServerHealth>();
    public DbSet<RuntimeOutboxMessage> Outbox => Set<RuntimeOutboxMessage>();
    public DbSet<McpServerCatalog> Catalogs => Set<McpServerCatalog>();

    protected override void OnModelCreating(ModelBuilder b)
    {
        b.HasDefaultSchema(Schema);
        var cmp = new ValueComparer<IReadOnlyList<string>>((x, y) => x!.SequenceEqual(y!), x => x.Aggregate(0, (h, s) => HashCode.Combine(h, s)), x => x.ToArray());

        b.Entity<McpServerConfigRecord>(e =>
        {
            e.ToTable("mcp_server_config");
            e.HasKey(x => x.ServerId);
            e.Property(x => x.Name).HasMaxLength(120).IsRequired();
            e.Property(x => x.Transport).HasMaxLength(32).IsRequired();
            e.Property(x => x.HostingMode).HasMaxLength(32).IsRequired();
            e.Property(x => x.Environment).HasMaxLength(32).IsRequired();
            e.Property(x => x.Endpoint).HasMaxLength(2048);
            e.Property(x => x.Command).HasMaxLength(500);
            e.Property(x => x.CredentialSecretRef).HasMaxLength(300);
            e.Property(x => x.Arguments).HasColumnType("jsonb")
                .HasConversion(v => JsonSerializer.Serialize(v, (JsonSerializerOptions?)null), v => (IReadOnlyList<string>)(JsonSerializer.Deserialize<string[]>(v, (JsonSerializerOptions?)null) ?? Array.Empty<string>()))
                .Metadata.SetValueComparer(cmp);
            e.HasIndex(x => new { x.TenantId, x.Enabled });
        });
        b.Entity<RuntimeOutboxMessage>(e =>
        {
            e.ToTable("outbox_message");
            e.HasKey(x => x.Id);
            e.Property(x => x.Type).HasMaxLength(100).IsRequired();
            e.Property(x => x.RoutingKey).HasMaxLength(150).IsRequired();
            e.Property(x => x.Payload).HasColumnType("jsonb").IsRequired();
            e.Property(x => x.CorrelationId).HasMaxLength(100).IsRequired();
            e.Property(x => x.LastError).HasMaxLength(500);
            e.HasIndex(x => x.OccurredAt).HasFilter("published_at IS NULL").HasDatabaseName("ix_runtime_outbox_unpublished");
        });
        b.Entity<McpServerHealth>(e =>
        {
            e.ToTable("mcp_server_health");
            e.HasKey(x => x.ServerId);
            e.Property(x => x.Status).HasMaxLength(32).IsRequired();
            e.Property(x => x.Error).HasMaxLength(500);
        });
        b.Entity<McpServerCatalog>(e =>
        {
            e.ToTable("mcp_server_catalog");
            e.HasKey(x => x.ServerId);
            e.Property(x => x.ContentHash).HasMaxLength(64).IsRequired();
            e.Property(x => x.ProtocolVersion).HasMaxLength(40);
            e.Property(x => x.ServerName).HasMaxLength(200);
            e.Property(x => x.ServerVersion).HasMaxLength(100);
            e.Property(x => x.Tools).HasColumnType("jsonb").IsRequired();
            e.Property(x => x.Resources).HasColumnType("jsonb").IsRequired();
            e.Property(x => x.Prompts).HasColumnType("jsonb").IsRequired();
        });
        b.Entity<InboxMessage>(e =>
        {
            e.ToTable("inbox_message");
            e.HasKey(x => x.MessageId);
            e.Property(x => x.Type).HasMaxLength(100).IsRequired();
        });
    }

    protected override void ConfigureConventions(ModelConfigurationBuilder c) => c.Properties<DateTimeOffset>().HaveColumnType("timestamptz");
}

internal sealed class RuntimeDesignTimeFactory : Microsoft.EntityFrameworkCore.Design.IDesignTimeDbContextFactory<RuntimeDbContext>
{
    public RuntimeDbContext CreateDbContext(string[] args) => new(RuntimeDb.Options(
        Environment.GetEnvironmentVariable("UNIO_MIGRATIONS_CONNECTION") ?? "Host=localhost;Database=unio;Username=unio_admin;Password=design-time-only"));
}

public static class RuntimeDb
{
    public static DbContextOptions<RuntimeDbContext> Options(string connectionString) =>
        new DbContextOptionsBuilder<RuntimeDbContext>()
            .UseNpgsql(connectionString, n => n.MigrationsHistoryTable("__ef_migrations_history", RuntimeDbContext.Schema).EnableRetryOnFailure(3))
            .UseSnakeCaseNamingConvention().Options;
}
