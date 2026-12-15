using UNIO.Domain.McpServers;

namespace UNIO.Application.McpServers;

public sealed record McpServerDto(
    Guid Id, string Name, string? Description, string Transport, string HostingMode, string Environment,
    string Status, string? Group, string? Endpoint, string? Command, IReadOnlyList<string> Arguments,
    IReadOnlyList<string> Tags, int ConnectTimeoutSeconds, int MaxRetries, bool CanControlLifecycle,
    DateTimeOffset CreatedAt, DateTimeOffset UpdatedAt)
{
    public static McpServerDto From(McpServer s) => new(
        s.Id, s.Name, s.Description, s.Transport.ToString(), s.HostingMode.ToString(), s.Environment.ToString(),
        s.Status.ToString(), s.Group, s.Endpoint?.ToString(), s.Command, s.Arguments, s.Tags,
        s.ConnectTimeoutSeconds, s.MaxRetries, s.HostingMode == McpHostingMode.Supervised, s.CreatedAt, s.UpdatedAt);
}

public sealed record PagedResult<T>(IReadOnlyList<T> Items, int Page, int PageSize, int TotalCount)
{
    public int TotalPages => PageSize == 0 ? 0 : (int)Math.Ceiling(TotalCount / (double)PageSize);
}

public sealed record McpServerFilter(string? Search, McpEnvironment? Environment, McpServerStatus? Status, string? Sort, int Page, int PageSize);

public interface IMcpServerRepository
{
    Task AddAsync(McpServer server, CancellationToken ct);
    /// <summary>Tenant scoping is applied by the data layer; ids from other tenants resolve to null.</summary>
    Task<McpServer?> GetAsync(Guid id, CancellationToken ct);
    Task<bool> NameExistsAsync(string name, McpEnvironment environment, CancellationToken ct);
    Task<PagedResult<McpServer>> ListAsync(McpServerFilter filter, CancellationToken ct);
}
