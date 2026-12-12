using System.Security.Claims;
using Zepwire.Server.Auth;
using Zepwire.Shared.Entities;

namespace Zepwire.Server.Services;

/// <summary>Outcome of resolving an authenticated user to a tenant.</summary>
public enum TenantResolutionKind
{
    /// <summary>Scoped to <see cref="TenantResolution.OrganizationId"/>.</summary>
    Scoped,

    /// <summary>Server/root admin: unrestricted (cross-tenant administration).</summary>
    Unrestricted,

    /// <summary>Authenticated identity could not be resolved to an organization.</summary>
    Unresolvable,
}

public readonly record struct TenantResolution(TenantResolutionKind Kind, string? OrganizationId);

/// <summary>
/// Shared tenant resolution used by TenantContextMiddleware (HTTP) and
/// ViewerHub (SignalR) so both enforce identical scoping:
/// - Lookup via IDataService.GetUserByName (NameIdentifier claim, falling
///   back to identity name); the DB row is authoritative, no claim trusted.
/// - Server/root admins stay unrestricted.
/// - Organization admins scope to a validated X-OrganizationId header
///   (home org or direct child, mirroring ApiAuthorizationFilter) or their
///   home org. Never unrestricted.
/// - All other users scope to their home org.
/// - Lookup failure / no organization => Unresolvable (fail-closed).
/// </summary>
public static class TenantResolver
{
    public static async Task<TenantResolution> ResolveAsync(ClaimsPrincipal? user, string? organizationHeader, IDataService dataService)
    {
        var userId = user?.FindFirst(ClaimTypes.NameIdentifier)?.Value;
        var lookupName = !string.IsNullOrWhiteSpace(userId) ? userId : user?.Identity?.Name;
        if (string.IsNullOrWhiteSpace(lookupName))
        {
            return new TenantResolution(TenantResolutionKind.Unresolvable, null);
        }

        var userResult = await dataService.GetUserByName(lookupName);
        if (!userResult.IsSuccess || userResult.Value == null || string.IsNullOrWhiteSpace(userResult.Value.OrganizationID))
        {
            return new TenantResolution(TenantResolutionKind.Unresolvable, null);
        }

        var dbUser = userResult.Value;

        if (dbUser.IsServerAdmin || dbUser.IsRootServerAdmin)
        {
            return new TenantResolution(TenantResolutionKind.Unrestricted, null);
        }

        if (PermissionResolver.IsOrganizationAdmin(dbUser))
        {
            var orgId = await ResolveOrgAdminOrganizationIdAsync(organizationHeader, dataService, dbUser);
            return new TenantResolution(TenantResolutionKind.Scoped, orgId);
        }

        return new TenantResolution(TenantResolutionKind.Scoped, dbUser.OrganizationID);
    }

    // Mirrors ApiAuthorizationFilter's org-admin switch validation: the
    // requested org must be the admin's home org or a direct child of it.
    // Absent/invalid header falls back to the home org.
    private static async Task<string> ResolveOrgAdminOrganizationIdAsync(string? organizationHeader, IDataService dataService, ZepwireUser dbUser)
    {
        var requestedOrgHeader = string.IsNullOrWhiteSpace(organizationHeader) ? null : organizationHeader.Trim();

        if (!string.IsNullOrWhiteSpace(requestedOrgHeader))
        {
            var requestedOrgResult = await dataService.GetOrganizationById(requestedOrgHeader);
            if (requestedOrgResult.IsSuccess &&
                (requestedOrgHeader == dbUser.OrganizationID ||
                 requestedOrgResult.Value.ParentOrganizationId == dbUser.OrganizationID))
            {
                return requestedOrgHeader;
            }
        }

        return dbUser.OrganizationID;
    }
}
