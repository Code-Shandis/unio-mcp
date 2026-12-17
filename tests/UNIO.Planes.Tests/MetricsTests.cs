using System.Diagnostics.Metrics;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using UNIO.Application.Abstractions;
using UNIO.Infrastructure;
using UNIO.Infrastructure.Messaging;
using UNIO.Infrastructure.Persistence;
using UNIO.Runtime.Messaging;
using UNIO.Runtime.Persistence;

namespace UNIO.Planes.Tests;

[Collection("planes")]
public sealed class MetricsTests(PlanesFixture fx)
{
    /// <summary>Reads the current value of a gauge the same way the Prometheus exporter would.</summary>
    private static double ReadGauge(string meterName, string instrument)
    {
        double value = double.NaN;
        using var l = new MeterListener();
        l.InstrumentPublished = (i, ml) => { if (i.Meter.Name == meterName && i.Name == instrument) ml.EnableMeasurementEvents(i); };
        l.SetMeasurementEventCallback<long>((_, v, _, _) => value = v);
        l.SetMeasurementEventCallback<double>((_, v, _, _) => value = v);
        l.Start();
        l.RecordObservableInstruments();
        return value;
    }

    [Fact]
    public async Task Control_outbox_gauges_report_backlog_and_age_of_oldest_unpublished_message()
    {
        var now = DateTimeOffset.UtcNow;
        await using (var admin = new UnioDbContext(new DbContextOptionsBuilder<UnioDbContext>().UseNpgsql(fx.AdminCs).UseSnakeCaseNamingConvention().Options, new PlanesFixture.NoTenant()))
        {
            await admin.Set<OutboxMessage>().Where(m => m.PublishedAt == null).ExecuteDeleteAsync();   // isolate from other tests' rows
            admin.Set<OutboxMessage>().AddRange(
                new OutboxMessage { Id = Guid.NewGuid(), TenantId = Guid.NewGuid(), Type = "t", Version = 1, RoutingKey = "t.v1", Payload = "{}", CorrelationId = "c", OccurredAt = now.AddMinutes(-10) },
                new OutboxMessage { Id = Guid.NewGuid(), TenantId = Guid.NewGuid(), Type = "t", Version = 1, RoutingKey = "t.v1", Payload = "{}", CorrelationId = "c", OccurredAt = now.AddMinutes(-1) },
                new OutboxMessage { Id = Guid.NewGuid(), TenantId = Guid.NewGuid(), Type = "t", Version = 1, RoutingKey = "t.v1", Payload = "{}", CorrelationId = "c", OccurredAt = now.AddHours(-5), PublishedAt = now.AddHours(-5) });
            await admin.SaveChangesAsync();
        }

        var services = new ServiceCollection();
        services.AddSingleton<ITenantContext, PlanesFixture.NoTenant>();
        services.AddInfrastructure(new ConfigurationBuilder().AddInMemoryCollection(fx.Settings).Build());
        await using var sp = services.BuildServiceProvider();
        var sampler = new OutboxMetricsSampler(sp.GetRequiredService<IServiceScopeFactory>(), NullLogger<OutboxMetricsSampler>.Instance);

        var (pending, age) = await sampler.SampleAsync(now, CancellationToken.None);

        Assert.Equal(2, pending);                       // the published row is not backlog
        Assert.InRange(age, 599, 601);                  // oldest unpublished is 10 minutes old
        Assert.Equal(2, ReadGauge("UNIO.Control.Outbox", "unio_control_outbox_pending"));
        Assert.InRange(ReadGauge("UNIO.Control.Outbox", "unio_control_outbox_oldest_pending_age_seconds"), 599, 601);

        // Unpublished rows with a bogus routing key would stall every relay started by later tests.
        await using var cleanup = new UnioDbContext(new DbContextOptionsBuilder<UnioDbContext>().UseNpgsql(fx.AdminCs).UseSnakeCaseNamingConvention().Options, new PlanesFixture.NoTenant());
        await cleanup.Set<OutboxMessage>().Where(m => m.Type == "t").ExecuteDeleteAsync();
    }

    [Fact]
    public async Task Runtime_outbox_gauges_report_zero_when_nothing_is_waiting()
    {
        var now = DateTimeOffset.UtcNow;
        await using (var admin = fx.RuntimeAdminDb())
            await admin.Outbox.Where(m => m.PublishedAt == null).ExecuteDeleteAsync();

        var sampler = new RuntimeOutboxMetricsSampler(new Factory(fx.RuntimeCs), NullLogger<RuntimeOutboxMetricsSampler>.Instance);
        var (pending, age) = await sampler.SampleAsync(now, CancellationToken.None);
        Assert.Equal(0, pending); Assert.Equal(0, age);

        await using (var admin = fx.RuntimeAdminDb())
        {
            admin.Outbox.Add(new RuntimeOutboxMessage { Id = Guid.NewGuid(), TenantId = Guid.NewGuid(), Type = "t", Version = 1, RoutingKey = "t.v1", Payload = "{}", CorrelationId = "c", OccurredAt = now.AddMinutes(-7) });
            await admin.SaveChangesAsync();
        }
        (pending, age) = await sampler.SampleAsync(now, CancellationToken.None);
        Assert.Equal(1, pending);
        Assert.InRange(age, 419, 421);
        Assert.Equal(1, ReadGauge("UNIO.Runtime.Outbox", "unio_runtime_outbox_pending"));

        await using var cleanup = fx.RuntimeAdminDb();
        await cleanup.Outbox.Where(m => m.Type == "t").ExecuteDeleteAsync();
    }

    private sealed class Factory(string cs) : IDbContextFactory<RuntimeDbContext>
    {
        public RuntimeDbContext CreateDbContext() => new(RuntimeDb.Options(cs));
    }
}
