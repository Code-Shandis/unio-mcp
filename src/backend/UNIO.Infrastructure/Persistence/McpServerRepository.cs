using Microsoft.EntityFrameworkCore;
using UNIO.Application.McpServers;
using UNIO.Domain.McpServers;

namespace UNIO.Infrastructure.Persistence;

internal sealed class McpServerRepository(UnioDbContext db) : IMcpServerRepository
{
    public async Task AddAsync(McpServer server, CancellationToken ct) => await db.McpServers.AddAsync(server, ct);

    public Task<McpServer?> GetAsync(Guid id, CancellationToken ct) => db.McpServers.FirstOrDefaultAsync(s => s.Id == id, ct);

    public Task<bool> NameExistsAsync(string name, McpEnvironment environment, CancellationToken ct) =>
        db.McpServers.AnyAsync(s => s.Name == name && s.Environment == environment, ct);

    public async Task<PagedResult<McpServer>> ListAsync(McpServerFilter f, CancellationToken ct)
    {
        var q = db.McpServers.AsNoTracking().AsQueryable();
        if (!string.IsNullOrWhiteSpace(f.Search))
        {
            var term = $"%{f.Search.Trim().Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_")}%";
            q = q.Where(s => EF.Functions.ILike(s.Name, term) || (s.Description != null && EF.Functions.ILike(s.Description, term)));
        }
        if (f.Environment is { } env) q = q.Where(s => s.Environment == env);
        if (f.Status is { } st) q = q.Where(s => s.Status == st);

        q = f.Sort switch
        {
            "-name" => q.OrderByDescending(s => s.Name),
            "created" => q.OrderBy(s => s.CreatedAt),
            "-created" => q.OrderByDescending(s => s.CreatedAt),
            "status" => q.OrderBy(s => s.Status).ThenBy(s => s.Name),
            "-status" => q.OrderByDescending(s => s.Status).ThenBy(s => s.Name),
            _ => q.OrderBy(s => s.Name),
        };

        var total = await q.CountAsync(ct);
        var items = await q.Skip((f.Page - 1) * f.PageSize).Take(f.PageSize).ToListAsync(ct);
        return new PagedResult<McpServer>(items, f.Page, f.PageSize, total);
    }
}
