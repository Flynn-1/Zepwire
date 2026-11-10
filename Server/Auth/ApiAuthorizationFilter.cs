using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Zepwire.Server.Services;
using Zepwire.Shared;
using Zepwire.Shared.Enums;
using System.Net;

namespace Zepwire.Server.Auth;

public class ApiAuthorizationFilter : IAsyncAuthorizationFilter
{
    private readonly IDataService _dataService;
    private readonly ILogger<ApiAuthorizationFilter> _logger;

    public ApiAuthorizationFilter(IDataService dataService, ILogger<ApiAuthorizationFilter> logger)
    {
        _dataService = dataService;
        _logger = logger;
    }

    public async Task OnAuthorizationAsync(AuthorizationFilterContext context)
    {
        await Authorize(context);
    }

    private async Task Authorize(AuthorizationFilterContext context)
    {
        var http = context.HttpContext;
        http.Request.Headers["OrganizationID"] = string.Empty;

        if (http.User.Identity?.IsAuthenticated == true)
        {
            var userResult = await _dataService.GetUserByName($"{http.User.Identity.Name}");
            if (userResult.IsSuccess)
            {
                var tab = MapPathToTab(http.Request.Path.Value ?? string.Empty);

                // 1. Strictly enforce global routes — only server admins may access them
                if (tab == "server-logs" || tab == "server-config")
                {
                    if (!userResult.Value.IsServerAdmin)
                    {
                        http.Response.StatusCode = (int)HttpStatusCode.Forbidden;
                        context.Result = new ContentResult
                        {
                            StatusCode = (int)HttpStatusCode.Forbidden,
                            Content = "403 Access Forbidden - Global Server Admin privileges required."
                        };
                        return;
                    }
                }

                // 2. Host Super Admins bypass ALL tenant RBAC
                if (userResult.Value.IsServerAdmin)
                {
                    string? orgId = null;
                    if (http.Request.Headers.TryGetValue("X-OrganizationId", out var customOrg) && !string.IsNullOrWhiteSpace(customOrg))
                    {
                        orgId = customOrg.ToString();
                    }
                    else
                    {
                        orgId = userResult.Value.OrganizationID;
                    }
                    if (string.IsNullOrWhiteSpace(orgId))
                    {
                        var defOrg = await _dataService.GetDefaultOrganization();
                        if (defOrg.IsSuccess) orgId = defOrg.Value.ID;
                    }
                    http.Request.Headers["OrganizationID"] = orgId ?? string.Empty;
                    http.Request.Headers["OrganizationId"] = orgId ?? string.Empty;
                    return;
                }

                // 2b. IT Administrators / MSP Admins
                if (PermissionResolver.IsOrganizationAdmin(userResult.Value))
                {
                    string? orgId = null;
                    if (http.Request.Headers.TryGetValue("X-OrganizationId", out var customOrg) && !string.IsNullOrWhiteSpace(customOrg))
                    {
                        var requestedOrgId = customOrg.ToString();
                        var requestedOrgResult = await _dataService.GetOrganizationById(requestedOrgId);
                        if (requestedOrgResult.IsSuccess && (requestedOrgId == userResult.Value.OrganizationID || requestedOrgResult.Value.ParentOrganizationId == userResult.Value.OrganizationID))
                        {
                            orgId = requestedOrgId;
                        }
                    }
                    if (string.IsNullOrWhiteSpace(orgId))
                    {
                        orgId = userResult.Value.OrganizationID;
                    }
                    if (string.IsNullOrWhiteSpace(orgId))
                    {
                        var defOrg = await _dataService.GetDefaultOrganization();
                        if (defOrg.IsSuccess) orgId = defOrg.Value.ID;
                    }
                    http.Request.Headers["OrganizationID"] = orgId ?? string.Empty;
                    http.Request.Headers["OrganizationId"] = orgId ?? string.Empty;
                    // Fall through — continue to RBAC tab check
                }

                // 3. Self-service paths operate on the current user only — allow any authenticated user
                if (IsSelfServicePath(http.Request.Path.Value ?? string.Empty))
                {
                    if (!PermissionResolver.IsOrganizationAdmin(userResult.Value))
                    {
                        http.Request.Headers["OrganizationID"] = userResult.Value.OrganizationID;
                    }
                    return;
                }

                // 4. tab == null means the path is explicitly unmapped (e.g. GetRolePermissions GET)
                //    Allow any authenticated user through for these read-only unmapped paths.
                if (tab == null)
                {
                    if (!PermissionResolver.IsOrganizationAdmin(userResult.Value))
                    {
                        http.Request.Headers["OrganizationID"] = userResult.Value.OrganizationID;
                    }
                    return;
                }

                // 5. RBAC matrix check for all non-server-admin users
                var role = PermissionResolver.ResolveEffectiveRole(userResult.Value);
                var config = await _dataService.GetRolePermissions();
                var resolvedPermissions = PermissionResolver.ResolvePermissions(role, isServerAdmin: false, config);
                bool hasAccess = resolvedPermissions.Contains(tab) ||
                                 resolvedPermissions.Any(p => p.StartsWith(tab + ":")) ||
                                 (tab == "user-management" && resolvedPermissions.Any(p => p.StartsWith("users:"))) ||
                                 (tab == "remote-control" && resolvedPermissions.Any(p => p.StartsWith("remote-control:"))) ||
                                 (tab == "api-keys" && resolvedPermissions.Any(p => p.StartsWith("api-keys:")));

                if (!hasAccess)
                {
                    http.Response.StatusCode = (int)HttpStatusCode.Forbidden;
                    context.Result = new ContentResult
                    {
                        StatusCode = (int)HttpStatusCode.Forbidden,
                        Content = "403 Access Forbidden - Permission issue, please contact your Administrator"
                    };
                    return;
                }

                if (!PermissionResolver.IsOrganizationAdmin(userResult.Value))
                {
                    http.Request.Headers["OrganizationID"] = userResult.Value.OrganizationID;
                }
                return;
            }
        }

        if (http.Request.Headers.TryGetValue(AppConstants.ApiKeyHeaderName, out var apiHeaderValue))
        {
            var headerComponents = apiHeaderValue.ToString().Split(":");
            if (headerComponents.Length < 2)
            {
                http.Response.StatusCode = (int)HttpStatusCode.Forbidden;
                context.Result = new UnauthorizedResult();
                return;
            };

            var keyId = headerComponents[0].Trim();
            var secret = headerComponents[1].Trim();

            var isValid = await _dataService.ValidateApiKey(
                       keyId,
                       secret,
                       http.Request.Path,
                       $"{http.Connection.RemoteIpAddress}");

            if (isValid)
            {
                var keyResult = await _dataService.GetApiKey(keyId);

                if (keyResult.IsSuccess)
                {
                    var apiToken = keyResult.Value;

                    // ME-8: Reject expired tokens.
                    if (apiToken.ExpiresAt.HasValue && apiToken.ExpiresAt.Value < DateTimeOffset.UtcNow)
                    {
                        _logger.LogWarning("API key {KeyId} rejected — token expired at {ExpiresAt}.", keyId, apiToken.ExpiresAt.Value);
                        http.Response.StatusCode = (int)HttpStatusCode.Unauthorized;
                        context.Result = new ContentResult
                        {
                            StatusCode = (int)HttpStatusCode.Unauthorized,
                            Content = "401 Unauthorized - API token has expired."
                        };
                        return;
                    }

                    var settings = await _dataService.GetSettings();
                    var orgConfig = await _dataService.GetOrganizationConfig(apiToken.OrganizationID);
                    if (!settings.AllowApiLogin && !orgConfig.AllowApiLogin)
                    {
                        http.Response.StatusCode = (int)HttpStatusCode.Forbidden;
                        context.Result = new ContentResult
                        {
                            StatusCode = (int)HttpStatusCode.Forbidden,
                            Content = "403 Access Forbidden - API login/access is disabled for this organization."
                        };
                        return;
                    }

                    http.Request.Headers["OrganizationID"] = apiToken.OrganizationID;
                    http.Items["ValidatedApiToken"] = apiToken;

                    var tab = MapPathToTab(http.Request.Path.Value ?? string.Empty);

                    if (tab != null)
                    {
                        var adminOnlyTabs = new HashSet<string>
                        {
                            "user-management", "server-config", "server-logs", "organization",
                            "webhooks", "remediation", "patching", "branding"
                        };

                        if (adminOnlyTabs.Contains(tab))
                        {
                            http.Response.StatusCode = (int)HttpStatusCode.Forbidden;
                            context.Result = new ContentResult
                            {
                                StatusCode = (int)HttpStatusCode.Forbidden,
                                Content = "403 Access Forbidden - API keys cannot access administrative endpoints."
                            };
                            return;
                        }
                    }

                    // ME-8: Enforce token scope — skip check only for FullAccess tokens.
                    if (apiToken.Scope != ApiTokenScope.FullAccess)
                    {
                        var requiredScope = MapPathToScope(http.Request.Path.Value ?? string.Empty, http.Request.Method);
                        if (requiredScope != ApiTokenScope.None && !apiToken.Scope.HasFlag(requiredScope))
                        {
                            _logger.LogWarning(
                                "API key {KeyId} scope {Scope} does not include required {Required} for {Method} {Path}.",
                                keyId, apiToken.Scope, requiredScope, http.Request.Method, http.Request.Path);
                            http.Response.StatusCode = (int)HttpStatusCode.Forbidden;
                            context.Result = new ContentResult
                            {
                                StatusCode = (int)HttpStatusCode.Forbidden,
                                Content = $"403 Access Forbidden - API token scope does not permit this operation (requires {requiredScope})."
                            };
                            return;
                        }
                    }

                    return;
                }
            }
        }

        http.Response.StatusCode = (int)HttpStatusCode.Forbidden;
        context.Result = new ContentResult
        {
            StatusCode = (int)HttpStatusCode.Forbidden,
            Content = "403 Access Forbidden - Permission issue, please contact your Administrator"
        };
    }

    private string? MapPathToTab(string path)
    {
        var p = path.ToLowerInvariant();
        if (p.StartsWith("/api/devices") || p.StartsWith("/api/alerts") || p.StartsWith("/api/systeminfo") || p.StartsWith("/api/securityaudit") || p.StartsWith("/api/networkdiag")) return "inventory";
        if (p.StartsWith("/api/activities")) return "audit-logs";
        if (p.StartsWith("/api/scripting") || p.StartsWith("/api/scriptsapi") || p.StartsWith("/api/savedscripts") || p.StartsWith("/api/scriptresults")) return "scripts";
        if (p.StartsWith("/api/remotecontrol")) return "remote-control";
        if (p.StartsWith("/api/clientdownloads")) return "downloads";
        if (p.StartsWith("/api/agentupdate") || p.StartsWith("/api/custombinaries") || p.StartsWith("/api/custom-binaries")) return "deploy";
        if (p.StartsWith("/api/apikeys")) return "api-keys";
        if (p.StartsWith("/api/selfserviceapps")) return "self-service-apps";
        if (p.StartsWith("/api/serverlogs") || p.StartsWith("/api/maintenancelogs")) return "server-logs";
        if (p.StartsWith("/api/serverconfig")) return "server-config";
        if (p.StartsWith("/api/branding")) return "branding";
        if (p.StartsWith("/api/webhook")) return "webhooks";
        if (p.StartsWith("/api/remediation")) return "remediation";
        if (p.StartsWith("/api/patch")) return "patching";
        if (p.StartsWith("/api/services")) return "inventory";
        if (p.StartsWith("/api/teammembers")) return "organization";
        if (p.StartsWith("/api/filemanager")) return "inventory";
        if (p.StartsWith("/api/recordings")) return "remote-control";
        if (p.StartsWith("/api/filesharing")) return "self-service-apps";
        if (p.StartsWith("/api/organizationmanagement"))
        {
            if (p.Contains("getorganizationusers") || p.Contains("registeruser") || p.Contains("deleteuser") || p.Contains("updateuserrole") || p.Contains("resetusertwofactor") || p.Contains("generatereseturl"))
                return "user-management";
            if (p.Contains("saverolepermissions"))
                return "user-management"; // Only System Admins can save the RBAC matrix
            if (p.Contains("getrolepermissions"))
                return null; // All authenticated users can read the permissions config
            if (p.Contains("devicegroup") || p.Contains("userdevicegroups"))
                return "groups"; // Device Group endpoints map to groups tab
            return "organization";
        }
        return null;
    }

    private bool IsSelfServicePath(string path)
    {
        var p = path.ToLowerInvariant();
        return p.StartsWith("/api/useroptions");
    }

    /// <summary>
    /// Maps a request path + method to the minimum <see cref="ApiTokenScope"/> required.
    /// Returns <see cref="ApiTokenScope.None"/> when the route is public or unmapped.
    /// </summary>
    private static ApiTokenScope MapPathToScope(string path, string method)
    {
        var p = path.ToLowerInvariant();
        var isWrite = method is "POST" or "PUT" or "PATCH" or "DELETE";

        if (p.StartsWith("/api/devices") || p.StartsWith("/api/systeminfo") || p.StartsWith("/api/securityaudit") || p.StartsWith("/api/networkdiag") || p.StartsWith("/api/services") || p.StartsWith("/api/filemanager"))
            return isWrite ? ApiTokenScope.DevicesWrite : ApiTokenScope.DevicesRead;

        if (p.StartsWith("/api/alerts"))
            return isWrite ? ApiTokenScope.AlertsWrite : ApiTokenScope.AlertsRead;

        if (p.StartsWith("/api/scripting") || p.StartsWith("/api/scriptsapi") || p.StartsWith("/api/savedscripts"))
            return isWrite ? ApiTokenScope.ScriptsExecute : ApiTokenScope.ScriptsRead;

        if (p.StartsWith("/api/scriptresults"))
            return ApiTokenScope.ScriptsRead;

        if (p.StartsWith("/api/organizationmanagement") || p.StartsWith("/api/teammembers"))
            return isWrite ? ApiTokenScope.OrganizationWrite : ApiTokenScope.OrganizationRead;

        if (p.StartsWith("/api/filesharing") || p.StartsWith("/api/selfserviceapps"))
            return ApiTokenScope.DevicesRead;

        if (p.StartsWith("/api/recordings"))
            return ApiTokenScope.DevicesRead;

        // Public, auth, or unmapped paths — no scope restriction.
        return ApiTokenScope.None;
    }
}
