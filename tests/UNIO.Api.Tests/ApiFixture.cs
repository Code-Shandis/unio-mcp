using Microsoft.AspNetCore.Hosting;
using System.IdentityModel.Tokens.Jwt;
using System.Net.Http.Headers;
using System.Security.Claims;
using System.Text;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using Npgsql;
using Testcontainers.PostgreSql;
using Testcontainers.Redis;
using UNIO.Application.Abstractions;
using UNIO.Domain.Common;
using UNIO.Infrastructure.Persistence;

namespace UNIO.Api.Tests;

/// <summary>Real PostgreSQL + Redis containers, real migrations, runtime connects as the non-superuser role so RLS is genuinely enforced.</summary>
public sealed class ApiFixture : WebApplicationFactory<UNIO.Api.Program>, IAsyncLifetime
{
    public const string SigningKey = "test-signing-key-0123456789-abcdefghijklmnop";
    public const string AppPassword = "app_pw_test";

    private readonly PostgreSqlContainer _pg = new PostgreSqlBuilder().WithImage("postgres:17-alpine").WithUsername("unio_admin").WithPassword("admin_pw_test").WithDatabase("unio").Build();
    private readonly RedisContainer _redis = new RedisBuilder().WithImage("redis:7-alpine").Build();

    public string AdminConnection => _pg.GetConnectionString();
    public string AppConnection => new NpgsqlConnectionStringBuilder(_pg.GetConnectionString()) { Username = "unio_app", Password = AppPassword }.ConnectionString;
    public RedisContainer Redis => _redis;

    public async Task InitializeAsync()
    {
        await Task.WhenAll(_pg.StartAsync(), _redis.StartAsync());

        await using (var admin = new NpgsqlConnection(AdminConnection))
        {
            await admin.OpenAsync();
            await using var cmd = admin.CreateCommand();
            cmd.CommandText = $"CREATE ROLE unio_app LOGIN PASSWORD '{AppPassword}' NOSUPERUSER NOBYPASSRLS; GRANT USAGE ON SCHEMA public TO unio_app;";
            await cmd.ExecuteNonQueryAsync();
        }

        var opts = new DbContextOptionsBuilder<UnioDbContext>().UseNpgsql(AdminConnection).UseSnakeCaseNamingConvention().Options;
        await using var db = new UnioDbContext(opts, new NoTenant());
        await db.Database.MigrateAsync();
    }

    public new async Task DisposeAsync()
    {
        await base.DisposeAsync();
        await _pg.DisposeAsync();
        await _redis.DisposeAsync();
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.UseSetting("ConnectionStrings:Postgres", AppConnection);
        builder.UseSetting("ConnectionStrings:Redis", _redis.GetConnectionString());
        builder.UseSetting("Auth:Jwt:SigningKey", SigningKey);
        builder.UseSetting("Auth:Jwt:Issuer", "unio");
        builder.UseSetting("Auth:Jwt:Audience", "unio-api");
        builder.UseSetting("Egress:AllowPrivateNetworks", "false");
    }

    public static string Token(Guid tenantId)
    {
        var creds = new SigningCredentials(new SymmetricSecurityKey(Encoding.UTF8.GetBytes(SigningKey)), SecurityAlgorithms.HmacSha256);
        var jwt = new JwtSecurityToken("unio", "unio-api", [new Claim("sub", "test"), new Claim("tid", tenantId.ToString())],
            expires: DateTime.UtcNow.AddHours(1), signingCredentials: creds);
        return new JwtSecurityTokenHandler().WriteToken(jwt);
    }

    public HttpClient ClientFor(Guid tenantId)
    {
        var c = CreateClient();
        c.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", Token(tenantId));
        return c;
    }

    private sealed class NoTenant : ITenantContext { public TenantId TenantId => default; public bool HasTenant => false; }
}

[CollectionDefinition("api")]
public sealed class ApiCollection : ICollectionFixture<ApiFixture>;
