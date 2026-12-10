using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Zepwire.Server.Services;
using Zepwire.Shared;
using Zepwire.Shared.Enums;
using System.Net;

namespace Zepwire.Server.Auth;

public class ExpiringTokenFilter : ActionFilterAttribute, IAsyncAuthorizationFilter
{
    private readonly IDataService _dataService;
    private readonly IExpiringTokenService _expiringTokenService;
    private readonly ILogger<ExpiringTokenFilter> _logger;

    public ExpiringTokenFilter(
        IExpiringTokenService expiringTokenService,
        IDataService dataService,
        ILogger<ExpiringTokenFilter> logger)
    {
        _dataService = dataService;
        _expiringTokenService = expiringTokenService;
        _logger = logger;
    }

    public async Task OnAuthorizationAsync(AuthorizationFilterContext context)
    {
        try
        {
            await Authorize(context);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error while authorizing expiring token.");
            context.Result = new UnauthorizedResult();
        }
    }

    private async Task Authorize(AuthorizationFilterContext context)
    {
        var http = context.HttpContext;
        http.Request.Headers.Remove("OrganizationID");
        http.Request.Headers.Remove("OrganizationId");
        http.Request.Headers.Remove("X-OrganizationId");
        http.Items.Remove("ExpiringTokenContext");
        http.Items.Remove("ValidatedApiToken");

        if (http.User.Identity?.IsAuthenticated == true)
        {
            var identityName = http.User.Identity.Name ?? "";
            var userResult = await _dataService.GetUserByName(identityName);
            if (!userResult.IsSuccess)
            {
                var userId = http.User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value;
                if (!string.IsNullOrEmpty(userId))
                {
                    userResult = await _dataService.GetUserById(userId);
                }
            }

            if (!userResult.IsSuccess || userResult.Value == null)
            {
                http.Response.StatusCode = (int)HttpStatusCode.Forbidden;
                context.Result = new UnauthorizedResult();
                return;
            }

            http.Request.Headers["OrganizationID"] = userResult.Value.OrganizationID ?? string.Empty;
            http.Request.Headers["OrganizationId"] = userResult.Value.OrganizationID ?? string.Empty;
            return;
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

            var isValid = await _dataService.ValidateApiKey(
                keyId,
                secret,
                http.Request.Path,
                $"{http.Connection.RemoteIpAddress}");

            if (isValid)
            {
                var keyResult = await _dataService.GetApiKey(keyId);
                if (keyResult.IsSuccess && keyResult.Value != null)
                {
                    var apiToken = keyResult.Value;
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
                        context.Result = new ContentResult { StatusCode = 403, Content = "API token has no scopes." };
                        return;
                    }

                    var requiredScope = ApiAuthorizationFilter.MapPathToScope(http.Request.Path.Value ?? string.Empty, http.Request.Method);
                    if (apiToken.Scope != ApiTokenScope.FullAccess &&
                        requiredScope != ApiTokenScope.None &&
                        !apiToken.Scope.HasFlag(requiredScope))
                    {
                        context.Result = new ContentResult { StatusCode = 403, Content = $"API token missing required scope: {requiredScope}." };
                        return;
                    }

                    http.Request.Headers["OrganizationID"] = apiToken.OrganizationID;
                    http.Request.Headers["OrganizationId"] = apiToken.OrganizationID;
                    http.Items["ValidatedApiToken"] = apiToken;
                    return;
                }
            }
        }

        if (http.Request.Headers.TryGetValue(AppConstants.ExpiringTokenHeaderName, out var expiringToken))
        {
            var (isValid, tokenCtx) = await _expiringTokenService.TryGetContextAsync(expiringToken.ToString());
            if (isValid && tokenCtx is not null)
            {
                if (!string.IsNullOrWhiteSpace(tokenCtx.OrganizationId))
                {
                    http.Request.Headers["OrganizationID"] = tokenCtx.OrganizationId;
                    http.Request.Headers["OrganizationId"] = tokenCtx.OrganizationId;
                }
                http.Items["ExpiringTokenContext"] = tokenCtx;
                return;
            }
        }

        _logger.LogDebug("Expiring token authorization failed.");
        context.Result = new UnauthorizedResult();
    }
}
