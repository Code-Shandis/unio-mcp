using FluentValidation;
using UNIO.Application.Abstractions;
using UNIO.Domain.Common;
using UNIO.Domain.McpServers;
using UNIO.Shared;

namespace UNIO.Application.McpServers;

internal static class McpCache
{
    public static string Key(TenantId tenant, Guid id) => $"t:{tenant}:mcp-server:{id}";
    public static readonly TimeSpan Ttl = TimeSpan.FromSeconds(60);
}

// ---------- Register ----------
public sealed record RegisterMcpServerCommand(
    string Name, string? Description, McpTransport Transport, McpEnvironment Environment,
    string? Endpoint, string? Command, string[]? Arguments, string? Group, string[]? Tags,
    int ConnectTimeoutSeconds = 15, int MaxRetries = 3, string? CredentialSecretRef = null) : ICommand<McpServerDto>;

public sealed class RegisterMcpServerValidator : AbstractValidator<RegisterMcpServerCommand>
{
    public RegisterMcpServerValidator()
    {
        RuleFor(x => x.Name).NotEmpty().MaximumLength(McpServer.MaxNameLength);
        RuleFor(x => x.Description).MaximumLength(2000);
        RuleFor(x => x.Transport).IsInEnum();
        RuleFor(x => x.Environment).IsInEnum();
        RuleFor(x => x.Endpoint).MaximumLength(2048)
            .Must(e => e is null || Uri.TryCreate(e, UriKind.Absolute, out _)).WithMessage("Endpoint must be an absolute URL.");
        RuleFor(x => x.Command).MaximumLength(500);
        RuleFor(x => x.Arguments).Must(a => a is null || a.Length <= 50).WithMessage("At most 50 arguments.");
        RuleFor(x => x.Tags).Must(t => t is null || t.Length <= 20).WithMessage("At most 20 tags.");
        RuleFor(x => x.Group).MaximumLength(80);
        // A reference to a secret the runtime holds, never the secret itself: this value is stored and published to the runtime in clear text.
        RuleFor(x => x.CredentialSecretRef).MaximumLength(300)
            .Matches(@"^(env|file):[A-Za-z0-9._-]{1,100}$").When(x => !string.IsNullOrEmpty(x.CredentialSecretRef))
            .WithMessage("Credential must be a reference such as env:NAME or file:NAME, not the secret value.");
    }
}

internal sealed class RegisterMcpServerHandler(
    IMcpServerRepository repo, IUnitOfWork uow, ITenantContext tenant, IEndpointGuard guard, IClock clock)
    : ICommandHandler<RegisterMcpServerCommand, McpServerDto>
{
    public async Task<Result<McpServerDto>> HandleAsync(RegisterMcpServerCommand c, CancellationToken ct)
    {
        var hosting = c.Transport == McpTransport.Stdio ? McpHostingMode.Supervised : McpHostingMode.Remote;
        Uri? endpoint = c.Endpoint is null ? null : new Uri(c.Endpoint, UriKind.Absolute);

        if (endpoint is not null)
        {
            var allowed = await guard.ValidateAsync(endpoint, ct);
            if (allowed.IsFailure) return allowed.Error!;
        }

        var created = McpServer.Register(tenant.TenantId, c.Name, c.Description, c.Transport, hosting, c.Environment,
            endpoint, c.Command, c.Arguments, c.Group, c.Tags, c.ConnectTimeoutSeconds, c.MaxRetries,
            c.CredentialSecretRef, clock.UtcNow);
        if (created.IsFailure) return created.Error!;

        if (await repo.NameExistsAsync(created.Value.Name, c.Environment, ct))
            return Error.Conflict("mcp_server.name_taken", $"A server named '{created.Value.Name}' already exists in {c.Environment}.");

        await repo.AddAsync(created.Value, ct);
        await uow.SaveChangesAsync(ct);
        return McpServerDto.From(created.Value);
    }
}

// ---------- Get ----------
public sealed record GetMcpServerQuery(Guid Id) : IQuery<McpServerDto>;

internal sealed class GetMcpServerHandler(IMcpServerRepository repo, ICacheService cache, ITenantContext tenant)
    : IQueryHandler<GetMcpServerQuery, McpServerDto>
{
    public async Task<Result<McpServerDto>> HandleAsync(GetMcpServerQuery q, CancellationToken ct)
    {
        var dto = await cache.GetOrCreateAsync(McpCache.Key(tenant.TenantId, q.Id), async token =>
        {
            var s = await repo.GetAsync(q.Id, token);
            return s is null ? null : McpServerDto.From(s);
        }, McpCache.Ttl, ct);
        return dto is null ? Error.NotFound("mcp_server.not_found", "MCP server not found.") : dto;
    }
}

// ---------- List ----------
public sealed record ListMcpServersQuery(string? Search, McpEnvironment? Environment, McpServerStatus? Status,
    string? Sort, int Page = 1, int PageSize = 25) : IQuery<PagedResult<McpServerDto>>;

public sealed class ListMcpServersValidator : AbstractValidator<ListMcpServersQuery>
{
    public static readonly string[] SortFields = ["name", "-name", "created", "-created", "status", "-status"];
    public ListMcpServersValidator()
    {
        RuleFor(x => x.Page).GreaterThanOrEqualTo(1);
        RuleFor(x => x.PageSize).InclusiveBetween(1, 100);
        RuleFor(x => x.Search).MaximumLength(100);
        RuleFor(x => x.Sort).Must(s => s is null || SortFields.Contains(s)).WithMessage($"Sort must be one of: {string.Join(", ", SortFields)}.");
    }
}

internal sealed class ListMcpServersHandler(IMcpServerRepository repo) : IQueryHandler<ListMcpServersQuery, PagedResult<McpServerDto>>
{
    public async Task<Result<PagedResult<McpServerDto>>> HandleAsync(ListMcpServersQuery q, CancellationToken ct)
    {
        var page = await repo.ListAsync(new McpServerFilter(q.Search, q.Environment, q.Status, q.Sort, q.Page, q.PageSize), ct);
        return new PagedResult<McpServerDto>(page.Items.Select(McpServerDto.From).ToList(), page.Page, page.PageSize, page.TotalCount);
    }
}

// ---------- Enable / Disable / Delete ----------
public sealed record SetMcpServerEnabledCommand(Guid Id, bool Enabled) : ICommand<McpServerDto>;

internal sealed class SetMcpServerEnabledHandler(IMcpServerRepository repo, IUnitOfWork uow, ICacheService cache, ITenantContext tenant, IClock clock)
    : ICommandHandler<SetMcpServerEnabledCommand, McpServerDto>
{
    public async Task<Result<McpServerDto>> HandleAsync(SetMcpServerEnabledCommand c, CancellationToken ct)
    {
        var server = await repo.GetAsync(c.Id, ct);
        if (server is null) return Error.NotFound("mcp_server.not_found", "MCP server not found.");
        var r = c.Enabled ? server.Enable(clock.UtcNow) : server.Disable(clock.UtcNow);
        if (r.IsFailure) return r.Error!;
        await uow.SaveChangesAsync(ct);
        await cache.RemoveAsync(McpCache.Key(tenant.TenantId, c.Id), ct);
        return McpServerDto.From(server);
    }
}

public sealed record DeleteMcpServerCommand(Guid Id) : ICommand<Guid>;

internal sealed class DeleteMcpServerHandler(IMcpServerRepository repo, IUnitOfWork uow, ICacheService cache, ITenantContext tenant, IClock clock)
    : ICommandHandler<DeleteMcpServerCommand, Guid>
{
    public async Task<Result<Guid>> HandleAsync(DeleteMcpServerCommand c, CancellationToken ct)
    {
        var server = await repo.GetAsync(c.Id, ct);
        if (server is null) return Error.NotFound("mcp_server.not_found", "MCP server not found.");
        server.SoftDelete(clock.UtcNow);
        await uow.SaveChangesAsync(ct);
        await cache.RemoveAsync(McpCache.Key(tenant.TenantId, c.Id), ct);
        return c.Id;
    }
}
