using UNIO.Api.Infrastructure;
using UNIO.Application.Abstractions;
using UNIO.Application.McpServers;
using UNIO.Domain.McpServers;

namespace UNIO.Api.Endpoints;

public static class McpServerEndpoints
{
    public static RouteGroupBuilder MapMcpServers(this RouteGroupBuilder v1)
    {
        var g = v1.MapGroup("/mcp-servers").WithTags("MCP Servers").RequireAuthorization();

        g.MapGet("/", async (HttpContext http, IDispatcher d, string? search, McpEnvironment? environment, McpServerStatus? status,
                string? sort, CancellationToken ct, int page = 1, int pageSize = 25) =>
            (await d.QueryAsync(new ListMcpServersQuery(search, environment, status, sort, page, pageSize), ct)).ToHttp(http))
            .WithName("ListMcpServers");

        g.MapGet("/{id:guid}", async (HttpContext http, IDispatcher d, Guid id, CancellationToken ct) =>
            (await d.QueryAsync(new GetMcpServerQuery(id), ct)).ToHttp(http)).WithName("GetMcpServer");

        g.MapPost("/", async (HttpContext http, IDispatcher d, RegisterMcpServerCommand cmd, CancellationToken ct) =>
            (await d.SendAsync(cmd, ct)).ToHttp(http, s => Results.Created($"/api/v1/mcp-servers/{s.Id}", s))).WithName("RegisterMcpServer");

        g.MapPost("/{id:guid}/enable", async (HttpContext http, IDispatcher d, Guid id, CancellationToken ct) =>
            (await d.SendAsync(new SetMcpServerEnabledCommand(id, true), ct)).ToHttp(http));

        g.MapPost("/{id:guid}/disable", async (HttpContext http, IDispatcher d, Guid id, CancellationToken ct) =>
            (await d.SendAsync(new SetMcpServerEnabledCommand(id, false), ct)).ToHttp(http));

        g.MapDelete("/{id:guid}", async (HttpContext http, IDispatcher d, Guid id, CancellationToken ct) =>
            (await d.SendAsync(new DeleteMcpServerCommand(id), ct)).ToHttp(http, _ => Results.NoContent()));

        return g;
    }
}
