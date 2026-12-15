using System.Text;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.IdentityModel.Tokens;
using OpenTelemetry.Metrics;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;
using Serilog;
using UNIO.Api.Endpoints;
using UNIO.Api.Infrastructure;
using UNIO.Application;
using UNIO.Application.Abstractions;
using UNIO.Infrastructure;
using UNIO.Infrastructure.Persistence;

Log.Logger = new LoggerConfiguration().WriteTo.Console().CreateLogger();

// `UNIO.Api --healthcheck`: used by container HEALTHCHECK (chiseled images ship no curl/wget).
if (args.Contains("--healthcheck"))
{
    using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(3) };
    try { return (await http.GetAsync("http://localhost:8080/health/live")).IsSuccessStatusCode ? 0 : 1; }
    catch (HttpRequestException) { return 1; }
    catch (TaskCanceledException) { return 1; }
}

var builder = WebApplication.CreateBuilder(args);

builder.Host.UseSerilog(preserveStaticLogger: true, configureLogger: (ctx, sp, cfg) => cfg
    .ReadFrom.Configuration(ctx.Configuration)
    .Enrich.FromLogContext()
    .Enrich.WithProperty("Service", "unio-api")
    .WriteTo.Console(outputTemplate: "[{Timestamp:HH:mm:ss} {Level:u3}] {CorrelationId} {Message:lj}{NewLine}{Exception}"));

builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<ITenantContext, HttpTenantContext>();
builder.Services.AddApplication();
builder.Services.AddInfrastructure(builder.Configuration);

// ---- AuthN: JWT bearer. Signing key must be supplied by configuration/secret store; no default outside Development.
var jwt = builder.Configuration.GetSection("Auth:Jwt");
var signingKey = jwt["SigningKey"];
if (string.IsNullOrWhiteSpace(signingKey) || signingKey.Length < 32)
    throw new InvalidOperationException("Auth:Jwt:SigningKey must be configured with at least 32 characters.");
if (!builder.Environment.IsDevelopment() && !builder.Environment.IsEnvironment("Testing") && signingKey.StartsWith("dev-", StringComparison.Ordinal))
    throw new InvalidOperationException("A development signing key must not be used outside Development.");

builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer(o =>
{
    o.MapInboundClaims = false;
    o.TokenValidationParameters = new TokenValidationParameters
    {
        ValidIssuer = jwt["Issuer"], ValidAudience = jwt["Audience"],
        IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(signingKey)),
        ValidateIssuer = true, ValidateAudience = true, ValidateLifetime = true, ValidateIssuerSigningKey = true,
        ClockSkew = TimeSpan.FromSeconds(30),
    };
});
builder.Services.AddAuthorization(o =>
{
    // Every authenticated caller must carry a tenant. Fine-grained permissions arrive in Phase 2.
    var tenantRequired = new Microsoft.AspNetCore.Authorization.AuthorizationPolicyBuilder()
        .RequireAuthenticatedUser()
        .RequireAssertion(c => Guid.TryParse(c.User.FindFirst(HttpTenantContext.ClaimType)?.Value, out var t) && t != Guid.Empty).Build();
    o.DefaultPolicy = tenantRequired;
    o.FallbackPolicy = tenantRequired;
});

builder.Services.ConfigureHttpJsonOptions(o => o.SerializerOptions.Converters.Add(new System.Text.Json.Serialization.JsonStringEnumConverter()));
builder.Services.AddProblemDetails();
builder.Services.AddExceptionHandler<GlobalExceptionHandler>();
builder.Services.AddOpenApi();

builder.Services.AddRateLimiter(o =>
{
    o.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    // Per-tenant (or per-IP when anonymous). Redis-coordinated limits for multi-instance come with Phase 6.
    o.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(ctx =>
        RateLimitPartition.GetFixedWindowLimiter(
            ctx.User.FindFirst(HttpTenantContext.ClaimType)?.Value ?? ctx.Connection.RemoteIpAddress?.ToString() ?? "anon",
            _ => new FixedWindowRateLimiterOptions { PermitLimit = builder.Configuration.GetValue("RateLimit:PermitPerMinute", 600), Window = TimeSpan.FromMinutes(1), QueueLimit = 0 }));
});

builder.Services.AddHealthChecks()
    .AddNpgSql(builder.Configuration.GetConnectionString("Postgres")!, name: "postgres", tags: ["ready"])
    // Redis is an optimisation, not a source of truth: its outage degrades readiness but must not take the API out of rotation.
    .AddRedis(builder.Configuration.GetConnectionString("Redis")!, name: "redis", failureStatus: HealthStatus.Degraded, tags: ["ready"]);

var otlp = builder.Configuration["Otel:Endpoint"];
builder.Services.AddOpenTelemetry()
    .ConfigureResource(r => r.AddService("unio-api"))
    .WithTracing(t => { t.AddAspNetCoreInstrumentation().AddSource("UNIO.*"); if (otlp is not null) t.AddOtlpExporter(); })
    .WithMetrics(m => { m.AddAspNetCoreInstrumentation().AddRuntimeInstrumentation().AddMeter("UNIO.*").AddPrometheusExporter(); });

var app = builder.Build();

// `UNIO.Api --migrate` applies migrations with the admin connection and exits (used by the Helm pre-upgrade Job / compose init).
if (args.Contains("--migrate"))
{
    var admin = builder.Configuration.GetConnectionString("Migrations") ?? throw new InvalidOperationException("ConnectionStrings:Migrations is required for --migrate.");
    var opts = new DbContextOptionsBuilder<UnioDbContext>().UseNpgsql(admin).UseSnakeCaseNamingConvention().Options;
    await using var db = new UnioDbContext(opts, new MigrationTenant());
    await db.Database.MigrateAsync();
    Log.Information("Migrations applied");
    return 0;
}

app.UseMiddleware<CorrelationIdMiddleware>();
app.UseExceptionHandler();
app.UseSerilogRequestLogging();
app.UseAuthentication();
app.UseRateLimiter();
app.UseAuthorization();

app.MapOpenApi().AllowAnonymous();
app.MapPrometheusScrapingEndpoint("/metrics").AllowAnonymous();
app.MapHealthChecks("/health/live", new() { Predicate = _ => false }).AllowAnonymous();
app.MapHealthChecks("/health/ready", new() { Predicate = c => c.Tags.Contains("ready") }).AllowAnonymous();

var v1 = app.MapGroup("/api/v1");
v1.MapMcpServers();
v1.MapRuntimeState();

if (app.Environment.IsDevelopment())
    app.MapDevTokenEndpoint(builder.Configuration);

await app.RunAsync();
return 0;

namespace UNIO.Api
{
    public partial class Program;
}

internal sealed class MigrationTenant : ITenantContext
{
    public UNIO.Domain.Common.TenantId TenantId => default;
    public bool HasTenant => false;
}
