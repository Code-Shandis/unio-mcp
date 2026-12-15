using System.Security.Claims;
using UNIO.Application.Abstractions;
using UNIO.Domain.Common;

namespace UNIO.Api.Infrastructure;

/// <summary>
/// Tenant comes ONLY from the validated token's "tid" claim. Never from headers, query or body,
/// so a caller cannot choose another tenant.
/// </summary>
public sealed class HttpTenantContext(IHttpContextAccessor accessor) : ITenantContext
{
    public const string ClaimType = "tid";

    private Guid? Resolve() =>
        accessor.HttpContext?.User is { Identity.IsAuthenticated: true } user
        && Guid.TryParse(user.FindFirstValue(ClaimType), out var id) && id != Guid.Empty ? id : null;

    public bool HasTenant => Resolve() is not null;
    public TenantId TenantId => Resolve() is { } id ? new TenantId(id) : throw new InvalidOperationException("No tenant in the current context.");
}
