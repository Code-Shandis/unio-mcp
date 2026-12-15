using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using Microsoft.IdentityModel.Tokens;
using UNIO.Api.Infrastructure;

namespace UNIO.Api.Endpoints;

public static class DevTokenEndpoint
{
    public sealed record DevTokenRequest(Guid TenantId, string? Subject);

    /// <summary>Development ONLY (registered behind IsDevelopment). Replaced by OIDC in Phase 2.</summary>
    public static void MapDevTokenEndpoint(this WebApplication app, IConfiguration config)
    {
        app.MapPost("/dev/token", (DevTokenRequest req) =>
        {
            var jwt = config.GetSection("Auth:Jwt");
            var creds = new SigningCredentials(new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwt["SigningKey"]!)), SecurityAlgorithms.HmacSha256);
            var token = new JwtSecurityToken(jwt["Issuer"], jwt["Audience"],
                [new Claim("sub", req.Subject ?? "dev-user"), new Claim(HttpTenantContext.ClaimType, req.TenantId.ToString())],
                expires: DateTime.UtcNow.AddHours(8), signingCredentials: creds);
            return Results.Ok(new { accessToken = new JwtSecurityTokenHandler().WriteToken(token) });
        }).AllowAnonymous().WithTags("Development");
    }
}
