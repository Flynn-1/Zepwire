using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Zepwire.Server.Services;
using Zepwire.Shared;
using Zepwire.Shared.Entities;
using Zepwire.Shared.Enums;

namespace Zepwire.Server.Auth;

public class RequiresPermissionAttribute : TypeFilterAttribute
{
    public RequiresPermissionAttribute(string permissionId) : base(typeof(RequiresPermissionFilter))
    {
        Arguments = new object[] { permissionId };
    }
}

public class RequiresPermissionFilter : IAsyncAuthorizationFilter
{
    private readonly string _permissionId;
    private readonly IDataService _dataService;
    private readonly ILogger<RequiresPermissionFilter> _logger;

    public RequiresPermissionFilter(
        string permissionId,
        IDataService dataService,
        ILogger<RequiresPermissionFilter> logger)
    {
        _permissionId = permissionId;
        _dataService = dataService;
        _logger = logger;
    }

    public async Task OnAuthorizationAsync(AuthorizationFilterContext context)
    {
        var http = context.HttpContext;

        if (http.User.Identity?.IsAuthenticated == true)
        {
            var userResult = await _dataService.GetUserByName($"{http.User.Identity.Name}");
            if (!userResult.IsSuccess || userResult.Value == null)
            {
                context.Result = new ForbidResult("Unable to resolve caller identity for permission check.");
                return;
            }

            if (userResult.Value.IsServerAdmin)
            {
                return;
            }

            var role = PermissionResolver.ResolveEffectiveRole(userResult.Value);
            var config = await _dataService.GetRolePermissions();

            var resolvedPermissions = PermissionResolver.ResolvePermissions(role, isServerAdmin: false, config);
            if (resolvedPermissions.Contains(_permissionId))
            {
                return;
            }

            context.Result = new ContentResult { StatusCode = 403, Content = $"Permission required: {_permissionId}" };
            return;
        }

        if (http.Request.Headers.TryGetValue(AppConstants.ApiKeyHeaderName, out var apiHeaderValue))
        {
            ApiToken? apiToken = null;
            if (http.Items.TryGetValue("ValidatedApiToken", out var cachedObj) && cachedObj is ApiToken cachedToken)
            {
                apiToken = cachedToken;
            }
            else
            {
                var headerComponents = apiHeaderValue.ToString().Split(":", 2);
                if (headerComponents.Length >= 2)
                {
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
                            apiToken = keyResult.Value;
                            http.Items["ValidatedApiToken"] = apiToken;
                        }
                    }
                }
            }

            if (apiToken != null)
            {
                if (apiToken.ExpiresAt.HasValue && apiToken.ExpiresAt.Value <= DateTimeOffset.UtcNow)
                {
                    context.Result = new UnauthorizedResult();
                    return;
                }

                var settings = await _dataService.GetSettings();
                var orgConfig = await _dataService.GetOrganizationConfig(apiToken.OrganizationID);
                if (!settings.AllowApiLogin && !orgConfig.AllowApiLogin)
                {
                    context.Result = new ContentResult { StatusCode = 403, Content = "API login is disabled." };
                    return;
                }

                if (apiToken.Scope == ApiTokenScope.None)
                {
                    context.Result = new ContentResult { StatusCode = 403, Content = $"Permission required: {_permissionId}" };
                    return;
                }

                var requiredScope = MapPermissionToScope(_permissionId);
                if (apiToken.Scope == ApiTokenScope.FullAccess ||
                    (requiredScope != ApiTokenScope.None && apiToken.Scope.HasFlag(requiredScope)))
                {
                    return;
                }

                context.Result = new ContentResult { StatusCode = 403, Content = $"Permission required: {_permissionId}" };
                return;
            }
        }

        context.Result = new UnauthorizedResult();
    }

    private static ApiTokenScope MapPermissionToScope(string permissionId)
    {
        var p = permissionId.ToLowerInvariant();
        if (p is "inventory:view" or "inventory:export" or "groups:view" or "remote-control:view")
            return ApiTokenScope.DevicesRead;
        if (p.StartsWith("inventory:") || p.StartsWith("groups:") || p.StartsWith("remote-control:") || p.StartsWith("patching:") || p is "deploy" or "downloads" or "self-service-apps")
            return ApiTokenScope.DevicesWrite;
        if (p is "scripts:view")
            return ApiTokenScope.ScriptsRead;
        if (p.StartsWith("scripts:") || p.StartsWith("remediation:"))
            return ApiTokenScope.ScriptsExecute;
        if (p is "audit-logs:view" or "audit-logs:export")
            return ApiTokenScope.AlertsRead;
        if (p is "users:view")
            return ApiTokenScope.OrganizationRead;
        if (p.StartsWith("users:") || p.StartsWith("api-keys:") || p is "organization" or "branding" or "webhooks")
            return ApiTokenScope.OrganizationWrite;

        return ApiTokenScope.None;
    }
}
