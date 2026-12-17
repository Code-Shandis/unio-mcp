using System.IdentityModel.Tokens.Jwt;
using System.Net.Http.Headers;
using System.Security.Claims;
using System.Text;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.IdentityModel.Tokens;
using Npgsql;
using Testcontainers.PostgreSql;
using Testcontainers.RabbitMq;
using Testcontainers.Redis;
using UNIO.Application.Abstractions;
using UNIO.Domain.Common;
using UNIO.Infrastructure;
using UNIO.Infrastructure.Persistence;
using UNIO.Runtime;
using UNIO.Runtime.Persistence;

namespace UNIO.Planes.Tests;

/// <summary>Shared infrastructure for the three planes. Each plane is started as its own in-process host, like separate deployments.</summary>
public sealed class PlanesFixture : IAsyncLifetime
{
    public const string JwtKey = "test-signing-key-0123456789-abcdefghijklmnop";
    public const string MsgKey = "test-inter-plane-hmac-key-0123456789";
    public const string AppPw = "app_pw_test", RuntimePw = "runtime_pw_test";

    private readonly PostgreSqlContainer _pg = new PostgreSqlBuilder("postgres:17-alpine").WithUsername("unio_admin").WithPassword("admin_pw_test").WithDatabase("unio").Build();
    private readonly RedisContainer _redis = new RedisBuilder("redis:7-alpine").Build();
    public readonly RabbitMqContainer Rabbit = new RabbitMqBuilder("rabbitmq:4.0-alpine").WithUsername("unio").WithPassword("unio_mq_pw").Build();

    public string AdminCs => _pg.GetConnectionString();
    public string AppCs => new NpgsqlConnectionStringBuilder(AdminCs) { Username = "unio_app", Password = AppPw }.ConnectionString;
    public string RuntimeCs => new NpgsqlConnectionStringBuilder(AdminCs) { Username = "unio_runtime", Password = RuntimePw }.ConnectionString;

    public Dictionary<string, string?> Settings => new()
    {
        ["ConnectionStrings:Postgres"] = AppCs, ["ConnectionStrings:Redis"] = _redis.GetConnectionString(), ["ConnectionStrings:Runtime"] = RuntimeCs,
        ["Auth:Jwt:SigningKey"] = JwtKey, ["Auth:Jwt:Issuer"] = "unio", ["Auth:Jwt:Audience"] = "unio-api",
        ["Messaging:Host"] = Rabbit.Hostname, ["Messaging:Port"] = Rabbit.GetMappedPublicPort(5672).ToString(),
        ["Messaging:User"] = "unio", ["Messaging:Password"] = "unio_mq_pw", ["Messaging:SigningKey"] = MsgKey,
        ["Egress:AllowPrivateNetworks"] = "false", ["Gateway:ProbeIntervalSeconds"] = "5",
    };

    public async Task InitializeAsync()
    {
        await Task.WhenAll(_pg.StartAsync(), _redis.StartAsync(), Rabbit.StartAsync());
        await using (var c = new NpgsqlConnection(AdminCs))
        {
            await c.OpenAsync();
            await using var cmd = c.CreateCommand();
            cmd.CommandText = $"""
                CREATE ROLE unio_app LOGIN PASSWORD '{AppPw}' NOSUPERUSER NOBYPASSRLS;
                CREATE ROLE unio_runtime LOGIN PASSWORD '{RuntimePw}' NOSUPERUSER NOBYPASSRLS;
                GRANT USAGE ON SCHEMA public TO unio_app;
                """;
            await cmd.ExecuteNonQueryAsync();
        }
        await using (var db = new UnioDbContext(new DbContextOptionsBuilder<UnioDbContext>().UseNpgsql(AdminCs).UseSnakeCaseNamingConvention().Options, new NoTenant()))
            await db.Database.MigrateAsync();
        await using (var rdb = new RuntimeDbContext(RuntimeDb.Options(AdminCs)))
            await rdb.Database.MigrateAsync();
    }

    public async Task DisposeAsync() { await _pg.DisposeAsync(); await _redis.DisposeAsync(); await Rabbit.DisposeAsync(); }

    // ---- plane hosts ----
    public ControlApi StartControlApi() => new(this);

    /// <summary>unio-control-workers: the outbox relay and (unless disabled) the runtime-events consumer.</summary>
    public async Task<IHost> StartControlWorkersAsync(bool runtimeEventsConsumer = true)
    {
        var b = Host.CreateApplicationBuilder();
        b.Configuration.AddInMemoryCollection(Settings);
        b.Services.AddSingleton<ITenantContext, NoTenant>();
        b.Services.AddInfrastructure(b.Configuration).AddOutboxRelay();
        if (runtimeEventsConsumer) b.Services.AddRuntimeEventsConsumer();
        var h = b.Build(); await h.StartAsync(); return h;
    }

    /// <summary>unio-runtime: the config consumer. Note it is given ONLY the runtime role connection string.</summary>
    public async Task<IHost> StartRuntimeAsync()
    {
        var b = Host.CreateApplicationBuilder();
        b.Configuration.AddInMemoryCollection(Settings);
        b.Services.AddRuntime(b.Configuration);
        var h = b.Build(); await h.StartAsync(); return h;
    }

    public RuntimeDbContext RuntimeAdminDb() => new(RuntimeDb.Options(AdminCs));

    public async Task<T?> EventuallyAsync<T>(Func<Task<T?>> probe, Func<T?, bool> done, int seconds = 40)
    {
        var until = DateTime.UtcNow.AddSeconds(seconds);
        T? last = default;
        while (DateTime.UtcNow < until) { last = await probe(); if (done(last)) return last; await Task.Delay(250); }
        return last;
    }

    public sealed class NoTenant : ITenantContext { public TenantId TenantId => default; public bool HasTenant => false; }
}

public sealed class ControlApi : WebApplicationFactory<UNIO.Api.Program>
{
    private readonly PlanesFixture _fx;
    public ControlApi(PlanesFixture fx) => _fx = fx;

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        foreach (var (k, v) in _fx.Settings) builder.UseSetting(k, v);
    }

    public HttpClient ClientFor(Guid tenant)
    {
        var creds = new SigningCredentials(new SymmetricSecurityKey(Encoding.UTF8.GetBytes(PlanesFixture.JwtKey)), SecurityAlgorithms.HmacSha256);
        var jwt = new JwtSecurityToken("unio", "unio-api", [new Claim("sub", "t"), new Claim("tid", tenant.ToString())], expires: DateTime.UtcNow.AddHours(1), signingCredentials: creds);
        var c = CreateClient();
        c.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", new JwtSecurityTokenHandler().WriteToken(jwt));
        return c;
    }
}

[CollectionDefinition("planes")]
public sealed class PlanesCollection : ICollectionFixture<PlanesFixture>;
