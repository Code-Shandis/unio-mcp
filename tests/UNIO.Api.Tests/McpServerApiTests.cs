using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Npgsql;

namespace UNIO.Api.Tests;

[Collection("api")]
public class McpServerApiTests(ApiFixture fx)
{
    private static object Body(string name, string url = "https://8.8.8.8/mcp") => new
    {
        name, description = "d", transport = "StreamableHttp", environment = "Development", endpoint = url, tags = new[] { "A", "b" },
    };

    private static async Task<JsonElement> Json(HttpResponseMessage r) => (await r.Content.ReadFromJsonAsync<JsonElement>());

    [Fact]
    public async Task Unauthenticated_requests_are_rejected()
    {
        using var c = fx.CreateClient();
        Assert.Equal(HttpStatusCode.Unauthorized, (await c.GetAsync("/api/v1/mcp-servers")).StatusCode);
    }

    [Fact]
    public async Task Token_without_tenant_claim_is_forbidden()
    {
        using var c = fx.CreateClient();
        c.DefaultRequestHeaders.Authorization = new("Bearer", ApiFixture.Token(Guid.Empty));
        Assert.Equal(HttpStatusCode.Forbidden, (await c.GetAsync("/api/v1/mcp-servers")).StatusCode);
    }

    [Fact]
    public async Task Register_get_list_roundtrip_is_persisted_in_postgres()
    {
        var tenant = Guid.NewGuid();
        using var c = fx.ClientFor(tenant);

        var created = await c.PostAsJsonAsync("/api/v1/mcp-servers", Body("roundtrip"));
        Assert.True(created.StatusCode == HttpStatusCode.Created, await created.Content.ReadAsStringAsync());
        var dto = await Json(created);
        var id = dto.GetProperty("id").GetGuid();
        Assert.Equal("Registered", dto.GetProperty("status").GetString());
        Assert.False(dto.GetProperty("canControlLifecycle").GetBoolean());
        Assert.Equal("a,b", string.Join(",", dto.GetProperty("tags").EnumerateArray().Select(t => t.GetString())));

        Assert.Equal(id, (await Json(await c.GetAsync($"/api/v1/mcp-servers/{id}"))).GetProperty("id").GetGuid());
        Assert.Equal(id, (await Json(await c.GetAsync($"/api/v1/mcp-servers/{id}"))).GetProperty("id").GetGuid()); // second hit via Redis

        var list = await Json(await c.GetAsync("/api/v1/mcp-servers?search=ROUNDTRIP&pageSize=10"));
        Assert.Equal(1, list.GetProperty("totalCount").GetInt32());

        // Independent verification straight in the database as admin (bypasses RLS: superuser).
        await using var conn = new NpgsqlConnection(fx.AdminConnection);
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand("SELECT count(*) FROM mcp_server WHERE id = @id AND tenant_id = @t", conn);
        cmd.Parameters.AddWithValue("id", id); cmd.Parameters.AddWithValue("t", tenant);
        Assert.Equal(1L, await cmd.ExecuteScalarAsync());
    }

    [Fact]
    public async Task Tenants_cannot_see_or_modify_each_others_servers()
    {
        using var a = fx.ClientFor(Guid.NewGuid());
        using var b = fx.ClientFor(Guid.NewGuid());
        var id = (await Json(await a.PostAsJsonAsync("/api/v1/mcp-servers", Body("secret-a")))).GetProperty("id").GetGuid();

        Assert.Equal(HttpStatusCode.NotFound, (await b.GetAsync($"/api/v1/mcp-servers/{id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await b.PostAsync($"/api/v1/mcp-servers/{id}/disable", null)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await b.DeleteAsync($"/api/v1/mcp-servers/{id}")).StatusCode);
        Assert.Equal(0, (await Json(await b.GetAsync("/api/v1/mcp-servers"))).GetProperty("totalCount").GetInt32());
        Assert.Equal(HttpStatusCode.OK, (await a.GetAsync($"/api/v1/mcp-servers/{id}")).StatusCode);
    }

    [Fact]
    public async Task Postgres_row_level_security_blocks_access_even_without_the_application_filter()
    {
        var tenant = Guid.NewGuid();
        using var c = fx.ClientFor(tenant);
        await c.PostAsJsonAsync("/api/v1/mcp-servers", Body("rls-target"));

        async Task<long> CountAs(string? tenantSetting)
        {
            await using var conn = new NpgsqlConnection(fx.AppConnection); // the real, non-superuser runtime role
            await conn.OpenAsync();
            if (tenantSetting is not null)
            {
                await using var set = new NpgsqlCommand("SELECT set_config('app.tenant_id', @t, false)", conn);
                set.Parameters.AddWithValue("t", tenantSetting);
                await set.ExecuteNonQueryAsync();
            }
            await using var q = new NpgsqlCommand("SELECT count(*) FROM mcp_server", conn); // deliberately NO WHERE clause
            return (long)(await q.ExecuteScalarAsync())!;
        }

        Assert.Equal(1, await CountAs(tenant.ToString()));
        Assert.Equal(0, await CountAs(Guid.NewGuid().ToString()));
        Assert.Equal(0, await CountAs(null));   // unset -> fail closed
        Assert.Equal(0, await CountAs(""));
    }

    [Theory]
    [InlineData("http://169.254.169.254/latest/meta-data/")]
    [InlineData("http://127.0.0.1:6379/")]
    [InlineData("https://10.0.0.8/mcp")]
    public async Task Ssrf_targets_are_refused(string url)
    {
        using var c = fx.ClientFor(Guid.NewGuid());
        var r = await c.PostAsJsonAsync("/api/v1/mcp-servers", Body("ssrf", url));
        Assert.Equal(HttpStatusCode.BadRequest, r.StatusCode);
        Assert.Equal("egress.blocked", (await Json(r)).GetProperty("code").GetString());
    }

    [Fact]
    public async Task Validation_errors_return_problem_details_with_field_errors_and_correlation_id()
    {
        using var c = fx.ClientFor(Guid.NewGuid());
        c.DefaultRequestHeaders.Add("X-Correlation-ID", "my-corr-123");
        var r = await c.PostAsJsonAsync("/api/v1/mcp-servers", Body("", "not-a-url"));
        Assert.Equal(HttpStatusCode.BadRequest, r.StatusCode);
        Assert.Equal("application/problem+json", r.Content.Headers.ContentType!.MediaType);
        var pd = await Json(r);
        Assert.True(pd.GetProperty("errors").TryGetProperty("Name", out _));
        Assert.Equal("my-corr-123", pd.GetProperty("correlationId").GetString());
        Assert.Equal("my-corr-123", r.Headers.GetValues("X-Correlation-ID").Single());
    }

    [Fact]
    public async Task Duplicate_name_conflicts_but_name_can_be_reused_after_delete()
    {
        using var c = fx.ClientFor(Guid.NewGuid());
        var id = (await Json(await c.PostAsJsonAsync("/api/v1/mcp-servers", Body("dup")))).GetProperty("id").GetGuid();
        Assert.Equal(HttpStatusCode.Conflict, (await c.PostAsJsonAsync("/api/v1/mcp-servers", Body("dup"))).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await c.DeleteAsync($"/api/v1/mcp-servers/{id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await c.GetAsync($"/api/v1/mcp-servers/{id}")).StatusCode);
        Assert.Equal(HttpStatusCode.Created, (await c.PostAsJsonAsync("/api/v1/mcp-servers", Body("dup"))).StatusCode);
    }

    [Fact]
    public async Task Disable_then_enable_updates_status_and_invalidates_cache()
    {
        using var c = fx.ClientFor(Guid.NewGuid());
        var id = (await Json(await c.PostAsJsonAsync("/api/v1/mcp-servers", Body("toggle")))).GetProperty("id").GetGuid();
        await c.GetAsync($"/api/v1/mcp-servers/{id}"); // warm cache

        Assert.Equal("Disabled", (await Json(await c.PostAsync($"/api/v1/mcp-servers/{id}/disable", null))).GetProperty("status").GetString());
        Assert.Equal("Disabled", (await Json(await c.GetAsync($"/api/v1/mcp-servers/{id}"))).GetProperty("status").GetString());
        Assert.Equal(HttpStatusCode.Conflict, (await c.PostAsync($"/api/v1/mcp-servers/{id}/disable", null)).StatusCode);
        Assert.Equal("Registered", (await Json(await c.PostAsync($"/api/v1/mcp-servers/{id}/enable", null))).GetProperty("status").GetString());
    }

    [Fact]
    public async Task Health_endpoints_report_ready_with_both_stores_up()
    {
        using var c = fx.CreateClient();
        Assert.Equal(HttpStatusCode.OK, (await c.GetAsync("/health/live")).StatusCode);
        var ready = await c.GetAsync("/health/ready");
        Assert.Equal(HttpStatusCode.OK, ready.StatusCode);
        Assert.Equal("Healthy", await ready.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Metrics_and_openapi_are_exposed()
    {
        using var c = fx.CreateClient();
        Assert.Equal(HttpStatusCode.OK, (await c.GetAsync("/openapi/v1.json")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await c.GetAsync("/metrics")).StatusCode);
    }
}

// Runs last by name; stops Redis, so it lives in its own class to keep the shared container healthy for the others.
[Collection("api-redis-outage")]
public class RedisOutageTests
{
    [Fact]
    public async Task Api_keeps_serving_reads_and_writes_when_redis_is_down()
    {
        await using var fx = new ApiFixture();
        await fx.InitializeAsync();
        using var c = fx.ClientFor(Guid.NewGuid());
        var id = (await (await c.PostAsJsonAsync("/api/v1/mcp-servers", new { name = "survivor", transport = "StreamableHttp", environment = "Development", endpoint = "https://8.8.8.8/" }))
            .Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();

        await fx.Redis.StopAsync();

        var get = await c.GetAsync($"/api/v1/mcp-servers/{id}");
        Assert.Equal(HttpStatusCode.OK, get.StatusCode);                         // read falls back to PostgreSQL
        Assert.Equal(HttpStatusCode.OK, (await c.PostAsync($"/api/v1/mcp-servers/{id}/disable", null)).StatusCode); // write + failed invalidation
        Assert.Equal(HttpStatusCode.OK, (await c.GetAsync("/health/live")).StatusCode);
        var ready = await c.GetAsync("/health/ready");
        Assert.Equal(HttpStatusCode.OK, ready.StatusCode);                       // Redis outage => Degraded, still in rotation
        Assert.Equal("Degraded", await ready.Content.ReadAsStringAsync());
    }
}
