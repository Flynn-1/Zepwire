using System.Diagnostics.CodeAnalysis;
using Zepwire.Server.Auth;

namespace Zepwire.Server.Extensions;

public static class IHeaderDictionaryExtensions
{
    public const string TrustedOrgContextHeader = "OrganizationID";

    /// <summary>
    /// If true, ensures that the user was authorized via <see cref="ApiAuthorizationFilter"/>,
    /// and is either an Administrator or is using a valid API access token.
    /// NOTE: Never fall back to client-supplied X-OrganizationId here; auth filters
    /// strip X-OrganizationId and populate OrganizationID with the verified tenant.
    /// </summary>
    public static bool TryGetOrganizationId(
        this IHeaderDictionary headers,
        [NotNullWhen(true)] out string? organizationId)
    {
        organizationId = null;

        if (headers.TryGetValue("OrganizationID", out var orgIdUpper) && !string.IsNullOrWhiteSpace(orgIdUpper))
        {
            organizationId = $"{orgIdUpper}";
            return true;
        }

        if (headers.TryGetValue("OrganizationId", out var orgId) && !string.IsNullOrWhiteSpace(orgId))
        {
            organizationId = $"{orgId}";
            return true;
        }

        return false;
    }
}
