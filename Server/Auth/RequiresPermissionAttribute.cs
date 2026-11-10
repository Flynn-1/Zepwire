using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Zepwire.Server.Services;
using Zepwire.Shared;
using System.Net;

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

        // API keys do not carry role information. They are authorized at the tab/path level
        // by ApiAuthorizationFilter; let valid keys pass through here so existing API
        // integrations keep working on non-administrative endpoints.
        if (http.Request.Headers.TryGetValue(AppConstants.ApiKeyHeaderName, out var apiHeaderValue))
        {
            var headerComponents = apiHeaderValue.ToString().Split(":");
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
                    return;
                }
            }
        }

        context.Result = new UnauthorizedResult();
    }
}
