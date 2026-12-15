using Microsoft.Extensions.DependencyInjection;
using UNIO.Application;
using UNIO.Application.Abstractions;
using UNIO.Application.McpServers;
using UNIO.Domain.Common;
using UNIO.Domain.McpServers;
using UNIO.Shared;

namespace UNIO.Application.Tests;

public class McpServerUseCaseTests
{
    private sealed class FakeTenant : ITenantContext { public TenantId TenantId { get; } = TenantId.New(); public bool HasTenant => true; }
    private sealed class FakeUow : IUnitOfWork { public int Saves; public Task<int> SaveChangesAsync(CancellationToken ct) { Saves++; return Task.FromResult(1); } }
    private sealed class FakeGuard(bool allow) : IEndpointGuard
    {
        public Task<Result> ValidateAsync(Uri e, CancellationToken ct) =>
            Task.FromResult(allow ? Result.Success() : Result.Failure(Error.Validation("egress.blocked", "blocked")));
    }
    private sealed class FakeCache : ICacheService
    {
        public Dictionary<string, object> Store = [];
        public int Loads;
        public async Task<T?> GetOrCreateAsync<T>(string key, Func<CancellationToken, Task<T?>> f, TimeSpan ttl, CancellationToken ct) where T : class
        {
            if (Store.TryGetValue(key, out var v)) return (T)v;
            Loads++;
            var r = await f(ct);
            if (r is not null) Store[key] = r;
            return r;
        }
        public Task RemoveAsync(string key, CancellationToken ct) { Store.Remove(key); return Task.CompletedTask; }
    }
    private sealed class FakeRepo : IMcpServerRepository
    {
        public List<McpServer> Items = [];
        public Task AddAsync(McpServer s, CancellationToken ct) { Items.Add(s); return Task.CompletedTask; }
        public Task<McpServer?> GetAsync(Guid id, CancellationToken ct) => Task.FromResult(Items.FirstOrDefault(i => i.Id == id));
        public Task<bool> NameExistsAsync(string n, McpEnvironment e, CancellationToken ct) => Task.FromResult(Items.Any(i => i.Name == n && i.Environment == e));
        public Task<PagedResult<McpServer>> ListAsync(McpServerFilter f, CancellationToken ct) => Task.FromResult(new PagedResult<McpServer>(Items, f.Page, f.PageSize, Items.Count));
    }

    private static (IDispatcher d, FakeRepo repo, FakeUow uow, FakeCache cache) Build(bool guardAllows = true)
    {
        var repo = new FakeRepo(); var uow = new FakeUow(); var cache = new FakeCache();
        var s = new ServiceCollection();
        s.AddApplication();
        s.AddSingleton<ITenantContext, FakeTenant>();
        s.AddSingleton<IMcpServerRepository>(repo);
        s.AddSingleton<IUnitOfWork>(uow);
        s.AddSingleton<ICacheService>(cache);
        s.AddSingleton<IEndpointGuard>(new FakeGuard(guardAllows));
        return (s.BuildServiceProvider().CreateScope().ServiceProvider.GetRequiredService<IDispatcher>(), repo, uow, cache);
    }

    private static RegisterMcpServerCommand Cmd(string name = "docs", string endpoint = "https://mcp.example.com/mcp") =>
        new(name, null, McpTransport.StreamableHttp, McpEnvironment.Development, endpoint, null, null, null, null);

    [Fact]
    public async Task Register_persists_and_saves()
    {
        var (d, repo, uow, _) = Build();
        var r = await d.SendAsync(Cmd());
        Assert.True(r.IsSuccess);
        Assert.Single(repo.Items);
        Assert.Equal(1, uow.Saves);
        Assert.False(r.Value.CanControlLifecycle); // remote endpoint
    }

    [Fact]
    public async Task Register_is_blocked_when_egress_guard_denies_and_nothing_is_saved()
    {
        var (d, repo, uow, _) = Build(guardAllows: false);
        var r = await d.SendAsync(Cmd(endpoint: "http://169.254.169.254/"));
        Assert.Equal("egress.blocked", r.Error!.Code);
        Assert.Empty(repo.Items);
        Assert.Equal(0, uow.Saves);
    }

    [Fact]
    public async Task Register_rejects_duplicate_name_in_same_environment()
    {
        var (d, _, _, _) = Build();
        await d.SendAsync(Cmd());
        var again = await d.SendAsync(Cmd());
        Assert.Equal(ErrorType.Conflict, again.Error!.Type);
    }

    [Fact]
    public async Task Validation_failures_are_returned_with_field_details()
    {
        var (d, repo, _, _) = Build();
        var r = await d.SendAsync(Cmd(name: "", endpoint: "not a url"));
        Assert.Equal(ErrorType.Validation, r.Error!.Type);
        Assert.Contains("Name", r.Error.Details!.Keys);
        Assert.Contains("Endpoint", r.Error.Details.Keys);
        Assert.Empty(repo.Items);
    }

    [Fact]
    public async Task Get_is_cached_and_invalidated_on_disable()
    {
        var (d, _, _, cache) = Build();
        var id = (await d.SendAsync(Cmd())).Value.Id;

        await d.QueryAsync(new GetMcpServerQuery(id));
        await d.QueryAsync(new GetMcpServerQuery(id));
        Assert.Equal(1, cache.Loads);

        await d.SendAsync(new SetMcpServerEnabledCommand(id, false));
        var after = await d.QueryAsync(new GetMcpServerQuery(id));
        Assert.Equal("Disabled", after.Value.Status);
        Assert.Equal(2, cache.Loads);
    }

    [Fact]
    public async Task Get_unknown_id_is_not_found()
    {
        var (d, _, _, _) = Build();
        Assert.Equal(ErrorType.NotFound, (await d.QueryAsync(new GetMcpServerQuery(Guid.NewGuid()))).Error!.Type);
    }

    [Theory]
    [InlineData(0, 25, "name")]
    [InlineData(1, 101, "name")]
    [InlineData(1, 25, "drop table")]
    public async Task List_validates_paging_and_sort(int page, int size, string sort)
    {
        var (d, _, _, _) = Build();
        Assert.Equal(ErrorType.Validation, (await d.QueryAsync(new ListMcpServersQuery(null, null, null, sort, page, size))).Error!.Type);
    }
}
