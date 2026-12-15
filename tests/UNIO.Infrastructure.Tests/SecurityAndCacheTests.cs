using System.Net;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using UNIO.Infrastructure.Caching;
using UNIO.Infrastructure.Security;

namespace UNIO.Infrastructure.Tests;

public class IpPolicyTests
{
    [Theory]
    [InlineData("127.0.0.1")] [InlineData("10.1.2.3")] [InlineData("172.16.0.1")] [InlineData("172.31.255.255")]
    [InlineData("192.168.1.1")] [InlineData("169.254.169.254")] [InlineData("100.64.0.1")] [InlineData("0.0.0.0")]
    [InlineData("224.0.0.1")] [InlineData("::1")] [InlineData("fe80::1")] [InlineData("fc00::1")] [InlineData("::ffff:10.0.0.1")]
    public void Blocks_non_public(string ip) => Assert.True(IpPolicy.IsNonPublic(IPAddress.Parse(ip)));

    [Theory]
    [InlineData("8.8.8.8")] [InlineData("1.1.1.1")] [InlineData("172.32.0.1")] [InlineData("2606:4700:4700::1111")]
    public void Allows_public(string ip) => Assert.False(IpPolicy.IsNonPublic(IPAddress.Parse(ip)));
}

public class EgressGuardTests
{
    private static EgressGuardAccessor Guard(EgressOptions? o = null) => new(o ?? new EgressOptions());

    [Theory]
    [InlineData("http://169.254.169.254/latest/meta-data")]
    [InlineData("http://127.0.0.1:8080/")]
    [InlineData("http://[::1]/")]
    [InlineData("https://10.0.0.5/mcp")]
    public async Task Blocks_private_literals(string url) =>
        Assert.Equal("egress.blocked", (await Guard().Validate(new Uri(url))).Error!.Code);

    [Fact]
    public async Task Blocks_userinfo_and_bad_scheme()
    {
        Assert.Equal("egress.userinfo", (await Guard().Validate(new Uri("https://a:b@8.8.8.8/"))).Error!.Code);
        Assert.Equal("egress.scheme", (await Guard().Validate(new Uri("ftp://8.8.8.8/"))).Error!.Code);
    }

    [Fact]
    public async Task Allows_public_literal_and_honours_allow_lists()
    {
        Assert.True((await Guard().Validate(new Uri("https://8.8.8.8/mcp"))).IsSuccess);
        Assert.True((await Guard(new EgressOptions { AllowedHosts = ["10.0.0.5"] }).Validate(new Uri("https://10.0.0.5/"))).IsSuccess);
        Assert.Equal("egress.port", (await Guard(new EgressOptions { AllowedPorts = [443] }).Validate(new Uri("https://8.8.8.8:8443/"))).Error!.Code);
    }

    // EgressGuard is internal; reach it through the DI-visible interface.
    private sealed class EgressGuardAccessor(EgressOptions o)
    {
        private readonly UNIO.Application.Abstractions.IEndpointGuard _g =
            new EgressGuard(Options.Create(o));
        public Task<UNIO.Shared.Result> Validate(Uri u) => _g.ValidateAsync(u, default);
    }
}

public class CacheFailOpenTests
{
    private sealed class BrokenCache : IDistributedCache
    {
        public byte[]? Get(string key) => throw new InvalidOperationException("redis down");
        public Task<byte[]?> GetAsync(string key, CancellationToken token = default) => throw new InvalidOperationException("redis down");
        public void Refresh(string key) => throw new InvalidOperationException();
        public Task RefreshAsync(string key, CancellationToken token = default) => throw new InvalidOperationException();
        public void Remove(string key) => throw new InvalidOperationException();
        public Task RemoveAsync(string key, CancellationToken token = default) => throw new InvalidOperationException("redis down");
        public void Set(string key, byte[] value, DistributedCacheEntryOptions options) => throw new InvalidOperationException();
        public Task SetAsync(string key, byte[] value, DistributedCacheEntryOptions options, CancellationToken token = default) => throw new InvalidOperationException("redis down");
    }

    private sealed record Item(string V);

    [Fact]
    public async Task Falls_back_to_source_when_cache_is_down()
    {
        var svc = new DistributedCacheService(new BrokenCache(), NullLogger<DistributedCacheService>.Instance);
        var v = await svc.GetOrCreateAsync("k", _ => Task.FromResult<Item?>(new Item("from-db")), TimeSpan.FromSeconds(5), default);
        Assert.Equal("from-db", v!.V);
        await svc.RemoveAsync("k", default); // must not throw
    }
}
