using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Zepwire.Server.Services;
using Zepwire.Shared;
using Zepwire.Shared.Entities;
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

        // Capture any requested org switch header before stripping all untrusted org headers.
        string? requestedOrgHeader = null;
        if (http.Request.Headers.TryGetValue("X-OrganizationId", out var customOrg) && !string.IsNullOrWhiteSpace(customOrg))
        {
            requestedOrgHeader = customOrg.ToString().Trim();
        }

        http.Request.Headers.Remove("OrganizationID");
        http.Request.Headers.Remove("OrganizationId");
        http.Request.Headers.Remove("X-OrganizationId");
        http.Items.Remove("ValidatedApiToken");

        if (http.User.Identity?.IsAuthenticated == true)
        {
            var userResult = await _dataService.GetUserByName($"{http.User.Identity.Name}");
            if (userResult.IsSuccess && userResult.Value != null)
            {
                var user = userResult.Value;

                var requestPath = http.Request.Path.Value ?? string.Empty;
                if (!user.TwoFactorEnabled && !IsTwoFactorEnrollmentOrSessionPath(requestPath))
                {
                    var settings = await _dataService.GetSettings();
                    var require2Fa = settings.Require2FA;
                    if (!require2Fa && !string.IsNullOrWhiteSpace(user.OrganizationID))
                    {
                        var effectivePolicy = await _dataService.GetEffectiveAuthPolicy(user.OrganizationID, user.Id);
                        require2Fa = effectivePolicy.Require2FA;
                    }
                    if (require2Fa)
                    {
                        http.Response.StatusCode = (int)HttpStatusCode.Forbidden;
                        context.Result = new ContentResult
                        {
                            StatusCode = (int)HttpStatusCode.Forbidden,
                            Content = "403 Access Forbidden - Two-factor authentication setup is required by policy."
                        };
                        return;
                    }
                }

                var tab = MapPathToTab(http.Request.Path.Value ?? string.Empty);

                // 1. Strictly enforce global routes — only server admins may access them
                if (tab == "server-logs" || tab == "server-config")
                {
                    if (!user.IsServerAdmin)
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

                // 2. Host Super Admins bypass tenant RBAC and may switch org via X-OrganizationId
                if (user.IsServerAdmin)
                {
                    string? orgId = requestedOrgHeader;
                    if (!string.IsNullOrWhiteSpace(orgId))
                    {
                        var orgCheck = await _dataService.GetOrganizationById(orgId);
                        if (!orgCheck.IsSuccess)
                        {
                            orgId = user.OrganizationID;
                        }
                    }
                    else
                    {
                        orgId = user.OrganizationID;
                    }

                    if (string.IsNullOrWhiteSpace(orgId))
                    {
                        var defOrg = await _dataService.GetDefaultOrganization();
                        if (defOrg.IsSuccess) orgId = defOrg.Value.ID;
                    }
                    SetVerifiedOrgHeaders(http, orgId);
                    return;
                }

                // 2b. IT Administrators / MSP Admins (validated MSP parent-child switch)
                string? resolvedOrgId = null;
                if (PermissionResolver.IsOrganizationAdmin(user))
                {
                    if (!string.IsNullOrWhiteSpace(requestedOrgHeader))
                    {
                        var requestedOrgResult = await _dataService.GetOrganizationById(requestedOrgHeader);
                        if (requestedOrgResult.IsSuccess &&
                            (requestedOrgHeader == user.OrganizationID ||
                             requestedOrgResult.Value.ParentOrganizationId == user.OrganizationID))
                        {
                            resolvedOrgId = requestedOrgHeader;
                        }
                    }

                    if (string.IsNullOrWhiteSpace(resolvedOrgId))
                    {
                        resolvedOrgId = user.OrganizationID;
                    }
                    if (string.IsNullOrWhiteSpace(resolvedOrgId))
                    {
                        var defOrg = await _dataService.GetDefaultOrganization();
                        if (defOrg.IsSuccess) resolvedOrgId = defOrg.Value.ID;
                    }
                }
                else
                {
                    resolvedOrgId = user.OrganizationID;
                }

                // 3. Self-service paths operate on the current user only
                if (IsSelfServicePath(http.Request.Path.Value ?? string.Empty))
                {
                    SetVerifiedOrgHeaders(http, resolvedOrgId);
                    return;
                }

                // 4. Explicitly allowlisted user-profile/session routes; fail-closed for all other unmapped routes
                if (tab == null)
                {
                    if (IsAllowlistedSessionRoute(http.Request.Path.Value ?? string.Empty))
                    {
                        SetVerifiedOrgHeaders(http, resolvedOrgId);
                        return;
                    }

                    http.Response.StatusCode = (int)HttpStatusCode.Forbidden;
                    context.Result = new ContentResult
                    {
                        StatusCode = (int)HttpStatusCode.Forbidden,
                        Content = "403 Access Forbidden - Unmapped route."
                    };
                    return;
                }

                // 5. RBAC matrix check for non-server-admin users
                var role = PermissionResolver.ResolveEffectiveRole(user);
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

                SetVerifiedOrgHeaders(http, resolvedOrgId);
                return;
            }
        }

        if (http.Request.Headers.TryGetValue(AppConstants.ApiKeyHeaderName, out var apiHeaderValue))
        {
            var headerComponents = apiHeaderValue.ToString().Split(":", 2);
            if (headerComponents.Length < 2)
            {
                http.Response.StatusCode = (int)HttpStatusCode.Unauthorized;
                context.Result = new UnauthorizedResult();
                return;
            }

            var keyId = headerComponents[0].Trim();
            var secret = headerComponents[1].Trim();

            var isValid = await ValidateApiKeyCachedAsync(http, keyId, secret);
            if (isValid)
            {
                var keyResult = await _dataService.GetApiKey(keyId);
                if (keyResult.IsSuccess && keyResult.Value != null)
                {
                    var apiToken = keyResult.Value;

                    if (apiToken.ExpiresAt.HasValue && apiToken.ExpiresAt.Value <= DateTimeOffset.UtcNow)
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

                    if (apiToken.Scope == ApiTokenScope.None)
                    {
                        http.Response.StatusCode = (int)HttpStatusCode.Forbidden;
                        context.Result = new ContentResult
                        {
                            StatusCode = (int)HttpStatusCode.Forbidden,
                            Content = "403 Access Forbidden - API token has no granted scopes."
                        };
                        return;
                    }

                    SetVerifiedOrgHeaders(http, apiToken.OrganizationID);
                    http.Items["ValidatedApiToken"] = apiToken;

                    var tab = MapPathToTab(http.Request.Path.Value ?? string.Empty);
                    if (tab == null)
                    {
                        if (!IsAllowlistedSessionRoute(http.Request.Path.Value ?? string.Empty) &&
                            !IsSelfServicePath(http.Request.Path.Value ?? string.Empty))
                        {
                            http.Response.StatusCode = (int)HttpStatusCode.Forbidden;
                            context.Result = new ContentResult
                            {
                                StatusCode = (int)HttpStatusCode.Forbidden,
                                Content = "403 Access Forbidden - Unmapped route."
                            };
                            return;
                        }
                    }
                    else
                    {
                        var adminOnlyTabs = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
                        {
                            "user-management", "server-config", "server-logs", "organization",
                            "webhooks", "remediation", "patching", "branding",
                            "self-service-apps", "deploy", "api-keys"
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

    private async Task<bool> ValidateApiKeyCachedAsync(HttpContext http, string keyId, string secret)
    {
        var cacheKey = $"ValidatedApiKeyResult:{keyId}";
        if (http.Items.TryGetValue(cacheKey, out var cached) && cached is bool b)
        {
            return b;
        }

        var isValid = await _dataService.ValidateApiKey(
            keyId,
            secret,
            http.Request.Path,
            $"{http.Connection.RemoteIpAddress}");
        http.Items[cacheKey] = isValid;
        return isValid;
    }

    private static void SetVerifiedOrgHeaders(HttpContext http, string? orgId)
    {
        var value = orgId ?? string.Empty;
        http.Request.Headers["OrganizationID"] = value;
        http.Request.Headers["OrganizationId"] = value;
    }

    private static string? MapPathToTab(string path)
    {
        var p = path.ToLowerInvariant();
        if (p.StartsWith("/api/devices") ||
            p.StartsWith("/api/alerts") ||
            p.StartsWith("/api/systeminfo") ||
            p.StartsWith("/api/securityaudit") ||
            p.StartsWith("/api/networkdiag") ||
            p.StartsWith("/api/services") ||
            p.StartsWith("/api/filemanager") ||
            p.StartsWith("/api/mdm") ||
            p.StartsWith("/api/eventlogs") ||
            p.StartsWith("/api/processes") ||
            p.StartsWith("/api/hardwarehealth") ||
            p.StartsWith("/api/scheduledtasks") ||
            p.StartsWith("/api/registry") ||
            p.StartsWith("/api/software"))
        {
            return "inventory";
        }
        if (p.StartsWith("/api/activities")) return "audit-logs";
        if (p.StartsWith("/api/scripting") || p.StartsWith("/api/scriptsapi") || p.StartsWith("/api/savedscripts") || p.StartsWith("/api/scriptresults")) return "scripts";
        if (p.StartsWith("/api/remotecontrol") || p.StartsWith("/api/rtcsignal") || p.StartsWith("/api/recordings")) return "remote-control";
        if (p.StartsWith("/api/clientdownloads")) return "downloads";
        if (p.StartsWith("/api/agentupdate") || p.StartsWith("/api/custombinaries") || p.StartsWith("/api/custom-binaries")) return "deploy";
        if (p.StartsWith("/api/apikeys")) return "api-keys";
        if (p.StartsWith("/api/selfserviceapps") || p.StartsWith("/api/filesharing")) return "self-service-apps";
        if (p.StartsWith("/api/serverlogs") || p.StartsWith("/api/maintenancelogs")) return "server-logs";
        if (p.StartsWith("/api/serverconfig")) return "server-config";
        if (p.StartsWith("/api/branding")) return "branding";
        if (p.StartsWith("/api/webhook")) return "webhooks";
        if (p.StartsWith("/api/remediation")) return "remediation";
        if (p.StartsWith("/api/patch")) return "patching";
        if (p.StartsWith("/api/teammembers")) return "organization";
        if (p.StartsWith("/api/organizationmanagement"))
        {
            if (p.Contains("getorganizationusers") || p.Contains("registeruser") || p.Contains("deleteuser") || p.Contains("updateuserrole") || p.Contains("resetusertwofactor") || p.Contains("revokeusersessions") || p.Contains("generatereseturl"))
                return "user-management";
            if (p.Contains("saverolepermissions"))
                return "user-management";
            if (p.TrimEnd('/') == "/api/organizationmanagement/getrolepermissions")
                return null;
            if (p.Contains("devicegroup") || p.Contains("userdevicegroups"))
                return "groups";
            return "organization";
        }
        return null;
    }

    private static bool IsSelfServicePath(string path)
    {
        var p = path.ToLowerInvariant();
        return p.StartsWith("/api/useroptions");
    }

    private static bool IsAllowlistedSessionRoute(string path)
    {
        var p = path.TrimEnd('/').ToLowerInvariant();
        return p == "/api/organizationmanagement/getrolepermissions";
    }

    private static bool IsTwoFactorEnrollmentOrSessionPath(string path)
    {
        var p = path.TrimEnd('/').ToLowerInvariant();
        return p == "/api/login/me" ||
               p == "/api/login/logout" ||
               p == "/api/login/twofactorsetup" ||
               p == "/api/login/twofactorenable" ||
               p == "/api/login/twofactormethods" ||
               p == "/api/login/sendemailtwofactorcode" ||
               p == "/api/login/verifyemailtwofactor" ||
               p == "/api/login/passkeyregisteroptions" ||
               p == "/api/login/passkeyregistercomplete";
    }

    internal static ApiTokenScope MapPathToScope(string path, string method)
    {
        var p = path.ToLowerInvariant();
        var isWrite = method is "POST" or "PUT" or "PATCH" or "DELETE";

        if (p.StartsWith("/api/devices") ||
            p.StartsWith("/api/systeminfo") ||
            p.StartsWith("/api/securityaudit") ||
            p.StartsWith("/api/networkdiag") ||
            p.StartsWith("/api/services") ||
            p.StartsWith("/api/filemanager") ||
            p.StartsWith("/api/mdm") ||
            p.StartsWith("/api/eventlogs") ||
            p.StartsWith("/api/processes") ||
            p.StartsWith("/api/hardwarehealth") ||
            p.StartsWith("/api/scheduledtasks") ||
            p.StartsWith("/api/registry") ||
            p.StartsWith("/api/software") ||
            p.StartsWith("/api/remotecontrol") ||
            p.StartsWith("/api/rtcsignal") ||
            p.StartsWith("/api/clientdownloads") ||
            p.StartsWith("/api/agentupdate") ||
            p.StartsWith("/api/custombinaries") ||
            p.StartsWith("/api/custom-binaries"))
        {
            return isWrite ? ApiTokenScope.DevicesWrite : ApiTokenScope.DevicesRead;
        }

        if (p.StartsWith("/api/alerts") || p.StartsWith("/api/activities"))
            return isWrite ? ApiTokenScope.AlertsWrite : ApiTokenScope.AlertsRead;

        if (p.StartsWith("/api/scripting") || p.StartsWith("/api/scriptsapi") || p.StartsWith("/api/savedscripts"))
            return isWrite ? ApiTokenScope.ScriptsExecute : ApiTokenScope.ScriptsRead;

        if (p.StartsWith("/api/scriptresults"))
            return isWrite ? ApiTokenScope.ScriptsExecute : ApiTokenScope.ScriptsRead;

        if (p.StartsWith("/api/organizationmanagement") || p.StartsWith("/api/teammembers") || p.StartsWith("/api/apikeys"))
            return isWrite ? ApiTokenScope.OrganizationWrite : ApiTokenScope.OrganizationRead;

        if (p.StartsWith("/api/filesharing") || p.StartsWith("/api/selfserviceapps") || p.StartsWith("/api/recordings"))
            return isWrite ? ApiTokenScope.DevicesWrite : ApiTokenScope.DevicesRead;

        return ApiTokenScope.None;
    }
}
