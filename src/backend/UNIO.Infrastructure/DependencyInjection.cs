using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using StackExchange.Redis;
using UNIO.Application.Abstractions;
using UNIO.Application.McpServers;
using UNIO.Infrastructure.Caching;
using UNIO.Infrastructure.Persistence;
using UNIO.Infrastructure.Security;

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
            .AddInterceptors(sp.GetRequiredService<TenantConnectionInterceptor>()));
        services.AddScoped<IUnitOfWork>(sp => sp.GetRequiredService<UnioDbContext>());
        services.AddScoped<IMcpServerRepository, McpServerRepository>();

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
        return services;
    }
}
