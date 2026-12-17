using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using StackExchange.Redis;
using UNIO.Application.Abstractions;
using UNIO.Application.McpServers;
using UNIO.Infrastructure.Caching;
using UNIO.Infrastructure.Persistence;
using UNIO.Infrastructure.Messaging;
using UNIO.Infrastructure.Security;
using UNIO.Messaging;

namespace UNIO.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration config)
    {
        var pg = config.GetConnectionString("Postgres") ?? throw new InvalidOperationException("ConnectionStrings:Postgres is required.");
        var redis = config.GetConnectionString("Redis") ?? throw new InvalidOperationException("ConnectionStrings:Redis is required.");

        services.AddScoped<TenantConnectionInterceptor>();
        services.AddDbContext<UnioDbContext>((sp, o) => o
            .UseNpgsql(pg, n => n.EnableRetryOnFailure(3)).UseSnakeCaseNamingConvention()
            .AddInterceptors(sp.GetRequiredService<TenantConnectionInterceptor>(), new OutboxInterceptor()));
        services.AddScoped<IUnitOfWork>(sp => sp.GetRequiredService<UnioDbContext>());
        services.AddScoped<IMcpServerRepository, McpServerRepository>();
        services.AddScoped<IRuntimeStateReader, RuntimeStateReader>();

        // abortOnConnectFail=false + short timeouts: a Redis outage must degrade, not hang or crash, the API.
        var redisOptions = ConfigurationOptions.Parse(redis);
        redisOptions.AbortOnConnectFail = false;
        redisOptions.ConnectTimeout = 1000;
        redisOptions.AsyncTimeout = 500;
        redisOptions.SyncTimeout = 500;
        services.AddStackExchangeRedisCache(o => o.ConfigurationOptions = redisOptions);
        services.AddSingleton<ICacheService, DistributedCacheService>();

        services.Configure<EgressOptions>(config.GetSection(EgressOptions.Section));
        services.AddSingleton<IEndpointGuard, EgressGuard>();
        services.Configure<MessagingOptions>(config.GetSection(MessagingOptions.Section));
        services.Configure<RetentionOptions>(config.GetSection(RetentionOptions.Section));
        return services;
    }

    /// <summary>Control-plane worker role: publishes the outbox to the message broker.</summary>
    public static IServiceCollection AddOutboxRelay(this IServiceCollection services) =>
        services.AddHostedService<OutboxRelayService>().AddHostedService<OutboxMetricsSampler>();

    /// <summary>Control-plane worker role: prunes published outbox rows, old inbox dedupe rows and stale worker registrations.</summary>
    public static IServiceCollection AddRetention(this IServiceCollection services) =>
        services.AddHostedService<RetentionService>();

    /// <summary>Control-plane worker role: consumes acknowledgements and worker status from the Runtime plane.</summary>
    public static IServiceCollection AddRuntimeEventsConsumer(this IServiceCollection services) =>
        services.AddHostedService<RuntimeEventsConsumer>();
}
