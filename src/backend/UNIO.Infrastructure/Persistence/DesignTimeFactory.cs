using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using UNIO.Application.Abstractions;
using UNIO.Domain.Common;

namespace UNIO.Infrastructure.Persistence;

internal sealed class DesignTimeFactory : IDesignTimeDbContextFactory<UnioDbContext>
{
    public UnioDbContext CreateDbContext(string[] args)
    {
        var cs = Environment.GetEnvironmentVariable("UNIO_MIGRATIONS_CONNECTION")
                 ?? "Host=localhost;Port=5432;Database=unio;Username=unio_admin;Password=design-time-only";
        var options = new DbContextOptionsBuilder<UnioDbContext>().UseNpgsql(cs).UseSnakeCaseNamingConvention().Options;
        return new UnioDbContext(options, new NoTenant());
    }

    private sealed class NoTenant : ITenantContext
    {
        public TenantId TenantId => default;
        public bool HasTenant => false;
    }
}
