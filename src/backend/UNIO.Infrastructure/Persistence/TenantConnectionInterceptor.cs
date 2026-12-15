using System.Data.Common;
using Microsoft.EntityFrameworkCore.Diagnostics;
using UNIO.Application.Abstractions;

namespace UNIO.Infrastructure.Persistence;

/// <summary>
/// Sets the PostgreSQL session variable that Row-Level Security policies read. Runs every time a pooled
/// connection is opened so a previous request's tenant can never leak through connection reuse.
/// With no tenant, the variable is the nil UUID and RLS matches no rows (fail closed).
/// </summary>
public sealed class TenantConnectionInterceptor(ITenantContext tenant) : DbConnectionInterceptor
{
    private string Value => tenant.HasTenant ? tenant.TenantId.Value.ToString() : Guid.Empty.ToString();

    public override async Task ConnectionOpenedAsync(DbConnection connection, ConnectionEndEventData eventData, CancellationToken ct = default)
    {
        await using var cmd = connection.CreateCommand();
        cmd.CommandText = "SELECT set_config('app.tenant_id', @t, false)";
        var p = cmd.CreateParameter(); p.ParameterName = "t"; p.Value = Value; cmd.Parameters.Add(p);
        await cmd.ExecuteNonQueryAsync(ct);
    }

    public override void ConnectionOpened(DbConnection connection, ConnectionEndEventData eventData)
    {
        using var cmd = connection.CreateCommand();
        cmd.CommandText = "SELECT set_config('app.tenant_id', @t, false)";
        var p = cmd.CreateParameter(); p.ParameterName = "t"; p.Value = Value; cmd.Parameters.Add(p);
        cmd.ExecuteNonQuery();
    }
}
