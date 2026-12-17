using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using UNIO.Application.Abstractions;
using UNIO.Infrastructure;
using UNIO.Infrastructure.Messaging;
using UNIO.Infrastructure.Persistence;
using UNIO.Messaging;
using UNIO.Runtime.Messaging;
using UNIO.Runtime.Persistence;

namespace UNIO.Planes.Tests;

[Collection("planes")]
public sealed class RetentionTests(PlanesFixture fx)
{
    private static readonly RetentionOptions Opts = new() { PublishedOutboxDays = 7, InboxDays = 14, WorkerHours = 24 };

    [Fact]
    public async Task Control_prunes_old_published_outbox_old_inbox_and_stale_workers_but_keeps_everything_else()
    {
        var now = DateTimeOffset.UtcNow;
        var oldPublished = Guid.NewGuid(); var freshPublished = Guid.NewGuid(); var oldUnpublished = Guid.NewGuid();
        var oldInbox = Guid.NewGuid(); var freshInbox = Guid.NewGuid();
        var staleWorker = Guid.NewGuid(); var liveWorker = Guid.NewGuid();

        await using (var admin = new UnioDbContext(new DbContextOptionsBuilder<UnioDbContext>().UseNpgsql(fx.AdminCs).UseSnakeCaseNamingConvention().Options, new PlanesFixture.NoTenant()))
        {
            OutboxMessage Row(Guid id, DateTimeOffset? published, DateTimeOffset occurred) => new()
            {
                Id = id, TenantId = Guid.NewGuid(), Type = "t", Version = 1, RoutingKey = "t.v1", Payload = "{}", CorrelationId = "c",
                OccurredAt = occurred, PublishedAt = published,
            };
            admin.Set<OutboxMessage>().AddRange(
                Row(oldPublished, now.AddDays(-30), now.AddDays(-30)),
                Row(freshPublished, now.AddDays(-1), now.AddDays(-1)),
                Row(oldUnpublished, null, now.AddDays(-30)));
            admin.Set<ControlInboxMessage>().AddRange(
                new ControlInboxMessage { MessageId = oldInbox, Type = "t", ProcessedAt = now.AddDays(-30) },
                new ControlInboxMessage { MessageId = freshInbox, Type = "t", ProcessedAt = now.AddDays(-1) });
            RuntimeWorker W(Guid id, DateTimeOffset seen) => new() { InstanceId = id, Role = "runtime", BuildVersion = "t", StartedAt = seen, ReportedAt = seen, LastSeenAt = seen };
            admin.Set<RuntimeWorker>().AddRange(W(staleWorker, now.AddDays(-3)), W(liveWorker, now.AddMinutes(-1)));
            await admin.SaveChangesAsync();
        }

        // Runs as the application role (unio_app), so this also proves the DELETE grants from the migration.
        var cfg = new ConfigurationBuilder().AddInMemoryCollection(fx.Settings).Build();
        var services = new ServiceCollection();
        services.AddSingleton<ITenantContext, PlanesFixture.NoTenant>();
        services.AddInfrastructure(cfg);
        await using var sp = services.BuildServiceProvider();
        var svc = new RetentionService(sp.GetRequiredService<IServiceScopeFactory>(), Options.Create(Opts), NullLogger<RetentionService>.Instance);

        var (outbox, inbox, workers) = await svc.RunOnceAsync(now, CancellationToken.None);
        Assert.True(outbox >= 1); Assert.True(inbox >= 1); Assert.True(workers >= 1);

        await using var check = new UnioDbContext(new DbContextOptionsBuilder<UnioDbContext>().UseNpgsql(fx.AdminCs).UseSnakeCaseNamingConvention().Options, new PlanesFixture.NoTenant());
        Assert.False(await check.Set<OutboxMessage>().AnyAsync(m => m.Id == oldPublished));
        Assert.True(await check.Set<OutboxMessage>().AnyAsync(m => m.Id == freshPublished));
        Assert.True(await check.Set<OutboxMessage>().AnyAsync(m => m.Id == oldUnpublished), "unpublished rows must never be pruned");
        Assert.False(await check.Set<ControlInboxMessage>().AnyAsync(m => m.MessageId == oldInbox));
        Assert.True(await check.Set<ControlInboxMessage>().AnyAsync(m => m.MessageId == freshInbox));
        Assert.False(await check.Set<RuntimeWorker>().AnyAsync(w => w.InstanceId == staleWorker));
        Assert.True(await check.Set<RuntimeWorker>().AnyAsync(w => w.InstanceId == liveWorker));

        // Leave nothing behind: an unpublished row with a bogus routing key would stall every relay started by later tests.
        await check.Set<OutboxMessage>().Where(m => m.Id == oldUnpublished || m.Id == freshPublished).ExecuteDeleteAsync();
    }

    [Fact]
    public async Task Runtime_prunes_old_published_outbox_and_old_inbox_under_the_runtime_role()
    {
        var now = DateTimeOffset.UtcNow;
        var oldPublished = Guid.NewGuid(); var oldUnpublished = Guid.NewGuid(); var freshPublished = Guid.NewGuid();
        var oldInbox = Guid.NewGuid(); var freshInbox = Guid.NewGuid();

        await using (var admin = fx.RuntimeAdminDb())
        {
            RuntimeOutboxMessage Row(Guid id, DateTimeOffset? published, DateTimeOffset occurred) => new()
            {
                Id = id, TenantId = Guid.NewGuid(), Type = "t", Version = 1, RoutingKey = "t.v1", Payload = "{}", CorrelationId = "c",
                OccurredAt = occurred, PublishedAt = published,
            };
            admin.Outbox.AddRange(Row(oldPublished, now.AddDays(-30), now.AddDays(-30)), Row(oldUnpublished, null, now.AddDays(-30)), Row(freshPublished, now.AddDays(-1), now.AddDays(-1)));
            admin.Inbox.AddRange(new InboxMessage { MessageId = oldInbox, Type = "t", ProcessedAt = now.AddDays(-30) }, new InboxMessage { MessageId = freshInbox, Type = "t", ProcessedAt = now.AddDays(-1) });
            await admin.SaveChangesAsync();
        }

        var factory = new RuntimeDbFactory(fx.RuntimeCs);
        var svc = new RuntimeRetentionService(factory, Options.Create(Opts), NullLogger<RuntimeRetentionService>.Instance);
        var (outbox, inbox) = await svc.RunOnceAsync(now, CancellationToken.None);
        Assert.True(outbox >= 1); Assert.True(inbox >= 1);

        await using var check = fx.RuntimeAdminDb();
        Assert.False(await check.Outbox.AnyAsync(m => m.Id == oldPublished));
        Assert.True(await check.Outbox.AnyAsync(m => m.Id == oldUnpublished), "unpublished rows must never be pruned");
        Assert.True(await check.Outbox.AnyAsync(m => m.Id == freshPublished));
        Assert.False(await check.Inbox.AnyAsync(m => m.MessageId == oldInbox));
        Assert.True(await check.Inbox.AnyAsync(m => m.MessageId == freshInbox));

        await check.Outbox.Where(m => m.Id == oldUnpublished || m.Id == freshPublished).ExecuteDeleteAsync();   // see the Control test: never leave unpublished junk
    }

    private sealed class RuntimeDbFactory(string cs) : IDbContextFactory<RuntimeDbContext>
    {
        public RuntimeDbContext CreateDbContext() => new(RuntimeDb.Options(cs));
    }
}
