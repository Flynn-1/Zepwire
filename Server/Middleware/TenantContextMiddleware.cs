using Zepwire.Server.Services;

namespace Zepwire.Server.Middleware;

/// <summary>
/// Activates the ambient tenant for the current HTTP request so the EF Core
/// query filters in <c>AppDb</c> restrict tenant-owned queries to the
/// authenticated user's organization. Must run after authentication
/// (HttpContext.User populated) and before endpoints execute.
///
/// Resolution (authenticated requests only):
/// - The user is loaded via <see cref="IDataService.GetUserByName"/> using
///   the NameIdentifier claim (falling back to the identity name). Reusing
///   GetUserByName keeps normalization identical to the rest of the server
///   (NFKC + invariant lowercase; matches UserName/NormalizedUserName/
///   Email/NormalizedEmail/Id) and is deterministic: an Id match is a
///   primary-key hit, so it wins over any name match.
/// - No OrganizationID claim is trusted: no issuer exists in this codebase
///   (Identity cookies carry NameIdentifier/Name only), so the DB row is
///   always authoritative.
/// - Server/root admins stay unrestricted (cross-tenant administration;
///   accepted deviation — ApiAuthorizationFilter still validates their
///   org-switch header downstream).
/// - Organization admins are scoped: a validated X-OrganizationId header
///   (self or direct child of the home org, exactly as ApiAuthorizationFilter
///   validates) scopes to that org; absent/invalid header scopes to the
///   home org. Never unrestricted.
/// - All other authenticated users scope to their home org.
///
/// Fail-closed: if an authenticated identity cannot be resolved (lookup
/// throws, user not found, or user has no organization), the request is
/// rejected with 403 and next() is not called. Unauthenticated requests
/// (login/register/health, agent/device-token paths with no user identity)
/// pass through with a null tenant.
///
/// SignalR: this middleware wraps the HTTP pipeline only. Hub invocations
/// arrive over an already-established WebSocket (the negotiate request is
/// HTTP, subsequent hub calls are not), so ViewerHub re-resolves the tenant
/// per invocation via the shared <see cref="TenantResolver"/> (FU4).
/// DesktopHub/AgentHub are device-token authenticated (no user identity)
/// and intentionally stay unrestricted: their per-device org checks
/// (DeviceTokenValidation / CallerHasAccessToDeviceAsync) enforce tenancy.
/// </summary>
public sealed class TenantContextMiddleware
{
    private readonly RequestDelegate _next;
    private readonly ILogger<TenantContextMiddleware> _logger;

    public TenantContextMiddleware(RequestDelegate next, ILogger<TenantContextMiddleware> logger)
    {
        _next = next;
        _logger = logger;
    }

    public async Task InvokeAsync(HttpContext context, ITenantContext tenantContext, IDataService dataService)
    {
        if (context.User?.Identity?.IsAuthenticated != true)
        {
            await _next(context);
            return;
        }

        TenantResolution resolution;
        try
        {
            string? orgHeader = null;
            if (context.Request.Headers.TryGetValue("X-OrganizationId", out var customOrg) && !string.IsNullOrWhiteSpace(customOrg))
            {
                orgHeader = customOrg.ToString();
            }

            resolution = await TenantResolver.ResolveAsync(context.User, orgHeader, dataService);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "TenantContextMiddleware: failed to resolve organization for authenticated user {UserName}; rejecting request.",
                context.User.Identity?.Name);
            context.Response.StatusCode = StatusCodes.Status403Forbidden;
            return;
        }

        if (resolution.Kind == TenantResolutionKind.Unresolvable)
        {
            _logger.LogWarning("TenantContextMiddleware: authenticated user {UserName} could not be resolved to an organization; rejecting request.",
                context.User.Identity?.Name);
            context.Response.StatusCode = StatusCodes.Status403Forbidden;
            return;
        }

        if (resolution.Kind == TenantResolutionKind.Unrestricted)
        {
            await _next(context);
            return;
        }

        using var scope = tenantContext.BeginScope(resolution.OrganizationId);
        await _next(context);
    }
}
