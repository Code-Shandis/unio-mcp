using UNIO.Api.Infrastructure;
using UNIO.Application.Abstractions;
using UNIO.Application.Runtime;

namespace UNIO.Api.Endpoints;

public static class RuntimeStateEndpoints
{
    /// <summary>What the Runtime plane has reported back to Control. Read-only; Control never calls the runtime.</summary>
    public static RouteGroupBuilder MapRuntimeState(this RouteGroupBuilder v1)
    {
        var g = v1.MapGroup("/runtime").WithTags("Runtime state").RequireAuthorization();

        g.MapGet("/status", async (HttpContext http, IDispatcher d, CancellationToken ct) =>
            (await d.QueryAsync(new GetRuntimeStatusQuery(), ct)).ToHttp(http)).WithName("GetRuntimeStatus");

        g.MapGet("/servers", async (HttpContext http, IDispatcher d, CancellationToken ct, int limit = 100) =>
            (await d.QueryAsync(new ListRuntimeServerSyncQuery(limit), ct)).ToHttp(http)).WithName("ListRuntimeServerSync");

        g.MapGet("/servers/{id:guid}/catalog", async (Guid id, HttpContext http, IDispatcher d, CancellationToken ct) =>
            (await d.QueryAsync(new GetServerCatalogQuery(id), ct)).ToHttp(http)).WithName("GetServerCatalog");

        return g;
    }
}
