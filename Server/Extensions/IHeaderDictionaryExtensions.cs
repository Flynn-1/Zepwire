using System.Diagnostics.CodeAnalysis;
using Zepwire.Server.Auth;

namespace Zepwire.Server.Extensions;

public static class IHeaderDictionaryExtensions
{
    /// <summary>
    /// If true, ensures that the user was authorized via <see cref="ApiAuthorizationFilter"/>,
    /// and is either an Administrator or is using a valid API access token.
    /// </summary>
    /// <param name="headers"></param>
    /// <param name="organizationId"></param>
    /// <returns></returns>
    public static bool TryGetOrganizationId(
        this IHeaderDictionary headers, 
        [NotNullWhen(true)] out string? organizationId)
    {
        organizationId = null;

        if (headers.TryGetValue("OrganizationId", out var orgId) && !string.IsNullOrWhiteSpace(orgId))
        {
            organizationId = $"{orgId}";
            return true;
        }

        if (headers.TryGetValue("OrganizationID", out var orgIdUpper) && !string.IsNullOrWhiteSpace(orgIdUpper))
        {
            organizationId = $"{orgIdUpper}";
            return true;
        }

        if (headers.TryGetValue("X-OrganizationId", out var xOrgId) && !string.IsNullOrWhiteSpace(xOrgId))
        {
            organizationId = $"{xOrgId}";
            return true;
        }

        return false;
    }
}
