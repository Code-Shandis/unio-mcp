using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using UNIO.Application.Abstractions;
using UNIO.Domain.McpServers;
using UNIO.Infrastructure.Messaging;

namespace UNIO.Infrastructure.Persistence;

public sealed class UnioDbContext(DbContextOptions<UnioDbContext> options, ITenantContext tenant)
    : DbContext(options), IUnitOfWork
{
    public DbSet<McpServer> McpServers => Set<McpServer>();
    public DbSet<OutboxMessage> Outbox => Set<OutboxMessage>();

    // Evaluated per query by EF: this is the application-level tenant filter (RLS is the database-level one).
    private Guid CurrentTenant => tenant.HasTenant ? tenant.TenantId.Value : Guid.Empty;

    protected override void OnModelCreating(ModelBuilder b)
    {
        var json = new JsonSerializerOptions(JsonSerializerDefaults.General);
        var listComparer = new ValueComparer<IReadOnlyList<string>>(
            (x, y) => x!.SequenceEqual(y!), x => x.Aggregate(0, (h, s) => HashCode.Combine(h, s)), x => x.ToArray());

        b.Entity<OutboxMessage>(e =>
        {
            // Platform-level (not tenant-filtered): the relay drains all tenants. Not exposed through any API.
            e.ToTable("outbox_message");
            e.HasKey(x => x.Id);
            e.Property(x => x.Type).HasMaxLength(100).IsRequired();
            e.Property(x => x.RoutingKey).HasMaxLength(150).IsRequired();
            e.Property(x => x.Payload).HasColumnType("jsonb").IsRequired();
            e.Property(x => x.CorrelationId).HasMaxLength(100).IsRequired();
            e.Property(x => x.TraceParent).HasMaxLength(100);
            e.Property(x => x.LastError).HasMaxLength(500);
            e.HasIndex(x => x.OccurredAt).HasFilter("published_at IS NULL").HasDatabaseName("ix_outbox_unpublished");
        });

        b.Entity<McpServer>(e =>
        {
            e.ToTable("mcp_server");
            e.HasKey(x => x.Id);
            e.Property(x => x.TenantId).IsRequired();
            e.Property(x => x.Name).HasMaxLength(McpServer.MaxNameLength).IsRequired();
            e.Property(x => x.Description).HasMaxLength(2000);
            e.Property(x => x.ConfigVersion).HasDefaultValue(1L);
            e.Property(x => x.Group).HasMaxLength(80);
            e.Property(x => x.Command).HasMaxLength(500);
            e.Property(x => x.CredentialSecretRef).HasMaxLength(300);
            e.Property(x => x.Transport).HasConversion<string>().HasMaxLength(32);
            e.Property(x => x.HostingMode).HasConversion<string>().HasMaxLength(32);
            e.Property(x => x.Environment).HasConversion<string>().HasMaxLength(32);
            e.Property(x => x.Status).HasConversion<string>().HasMaxLength(32);
            e.Property(x => x.Endpoint).HasConversion(u => u == null ? null : u.ToString(), s => s == null ? null : new Uri(s)).HasMaxLength(2048);
            e.Property(x => x.Arguments).HasColumnType("jsonb").Metadata.SetValueComparer(listComparer);
            e.Property(x => x.Arguments).HasConversion(
                v => JsonSerializer.Serialize(v, json), v => (IReadOnlyList<string>)(JsonSerializer.Deserialize<string[]>(v, json) ?? Array.Empty<string>()));
            e.Property(x => x.Tags).HasColumnType("jsonb").Metadata.SetValueComparer(listComparer);
            e.Property(x => x.Tags).HasConversion(
                v => JsonSerializer.Serialize(v, json), v => (IReadOnlyList<string>)(JsonSerializer.Deserialize<string[]>(v, json) ?? Array.Empty<string>()));

            // Optimistic concurrency via PostgreSQL's xmin system column (shadow property keeps the domain clean).
            e.Property<uint>("xmin").HasColumnType("xid").ValueGeneratedOnAddOrUpdate().IsConcurrencyToken();

            e.Ignore(x => x.DomainEvents);
            e.Ignore(x => x.IsDeleted);

            // Unique among live servers only, so soft-deleted names can be reused.
            e.HasIndex(x => new { x.TenantId, x.Environment, x.Name }).IsUnique().HasFilter("deleted_at IS NULL");
            e.HasIndex(x => new { x.TenantId, x.Status });

            e.HasQueryFilter(x => x.TenantId == CurrentTenant && x.DeletedAt == null);
        });
    }

    protected override void ConfigureConventions(ModelConfigurationBuilder c)
    {
        c.Properties<DateTimeOffset>().HaveColumnType("timestamptz");
    }

}
