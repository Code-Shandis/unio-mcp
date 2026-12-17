using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using UNIO.Messaging;
using UNIO.Runtime.Messaging;
using UNIO.Runtime.Persistence;

namespace UNIO.Runtime;

public static class DependencyInjection
{
    public static IServiceCollection AddRuntime(this IServiceCollection services, IConfiguration config)
    {
        var cs = config.GetConnectionString("Runtime") ?? throw new InvalidOperationException("ConnectionStrings:Runtime is required.");
        services.AddDbContextFactory<RuntimeDbContext>(o => o.UseNpgsql(cs, n => n.MigrationsHistoryTable("__ef_migrations_history", RuntimeDbContext.Schema).EnableRetryOnFailure(3)).UseSnakeCaseNamingConvention());
        services.Configure<MessagingOptions>(config.GetSection(MessagingOptions.Section));
        services.Configure<RetentionOptions>(config.GetSection(RetentionOptions.Section));
        services.AddHostedService<RuntimeRetentionService>();
        services.AddHostedService<RuntimeOutboxMetricsSampler>();
        services.AddSingleton<RuntimeIdentity>();
        services.Configure<UNIO.Runtime.Gateway.GatewayOptions>(config.GetSection(UNIO.Runtime.Gateway.GatewayOptions.Section));
        services.AddSingleton(sp => sp.GetRequiredService<Microsoft.Extensions.Options.IOptions<UNIO.Runtime.Gateway.GatewayOptions>>().Value);
        services.AddSingleton<UNIO.Runtime.Gateway.EndpointGuard>(sp => new(sp.GetRequiredService<UNIO.Runtime.Gateway.GatewayOptions>()));
        services.AddSingleton<UNIO.Runtime.Gateway.McpProber>(sp => new(sp.GetRequiredService<UNIO.Runtime.Gateway.EndpointGuard>(), sp.GetRequiredService<UNIO.Runtime.Gateway.GatewayOptions>()));
        services.AddHostedService<UNIO.Runtime.Gateway.ServerHealthWorker>();
        services.AddSingleton<McpConfigProcessor>();
        services.AddSingleton<McpConfigConsumer>();
        services.AddHostedService(sp => sp.GetRequiredService<McpConfigConsumer>());
        services.AddHostedService<AckReconciler>();
        services.AddHostedService<RuntimeOutboxRelay>();
        services.AddHostedService<WorkerStatusPublisher>();
        return services;
    }
}
