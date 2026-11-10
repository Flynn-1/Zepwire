using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.EntityFrameworkCore;
using Zepwire.Server.Data;
using Zepwire.Server.Services;
using Zepwire.Shared.Entities;
using Zepwire.Shared.Enums;

namespace Zepwire.Server.Auth;

[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method)]
public class ValidateDeviceAccessAttribute : TypeFilterAttribute
{
    public ValidateDeviceAccessAttribute(string routeParameterName = "deviceId") 
        : base(typeof(ValidateDeviceAccessFilter))
    {
        Arguments = new object[] { routeParameterName };
    }
}

public class ValidateDeviceAccessFilter : IAsyncActionFilter
{
    private readonly string _routeParameterName;
    private readonly IDataService _dataService;
    private readonly IAppDbFactory _dbFactory;

    public ValidateDeviceAccessFilter(string routeParameterName, IDataService dataService, IAppDbFactory dbFactory)
    {
        _routeParameterName = routeParameterName;
        _dataService = dataService;
        _dbFactory = dbFactory;
    }

    public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        // Extract deviceId from ActionArguments or RouteData
        if (!context.ActionArguments.TryGetValue(_routeParameterName, out var deviceIdObj) || 
            deviceIdObj is not string deviceId || string.IsNullOrWhiteSpace(deviceId))
        {
            if (!context.RouteData.Values.TryGetValue(_routeParameterName, out var routeVal) || 
                routeVal is not string rStr || string.IsNullOrWhiteSpace(rStr))
            {
                context.Result = new BadRequestObjectResult("Device ID is required.");
                return;
            }
            deviceId = rStr;
        }

        var http = context.HttpContext;

        // 1. Session-authenticated technician user
        if (http.User.Identity?.IsAuthenticated == true)
        {
            var userResult = await _dataService.GetUserByName(http.User.Identity.Name ?? string.Empty);
            if (!userResult.IsSuccess || userResult.Value == null || 
                !_dataService.DoesUserHaveAccessToDevice(deviceId, userResult.Value))
            {
                context.Result = new NotFoundObjectResult("Device not found or access denied.");
                return;
            }

            await next();
            return;
        }

        // 2. Validated API Token (populated exclusively by ApiAuthorizationFilter into HttpContext.Items)
        if (http.Items.TryGetValue("ValidatedApiToken", out var tokenObj) && tokenObj is ApiToken apiToken)
        {
            using var db = _dbFactory.GetContext();

            // A. Check for Server Admin API Key with FullAccess scope
            var isServerAdminOrg = await db.Organizations
                .AnyAsync(o => o.ID == apiToken.OrganizationID && o.IsDefaultOrganization);

            if (isServerAdminOrg && apiToken.Scope == ApiTokenScope.FullAccess)
            {
                if (await db.Devices.AnyAsync(d => d.ID == deviceId))
                {
                    await next();
                    return;
                }
            }

            // B. Enforce Standard Tenant Demarcation & MSP Parent-Child Hierarchy
            var hasAccess = await db.Devices.AnyAsync(d => 
                d.ID == deviceId && 
                (d.OrganizationID == apiToken.OrganizationID || 
                 db.Organizations.Any(o => o.ID == d.OrganizationID && o.ParentOrganizationId == apiToken.OrganizationID)));

            if (!hasAccess)
            {
                context.Result = new NotFoundObjectResult("Device not found or access denied.");
                return;
            }

            await next();
            return;
        }

        // Unauthenticated access attempt
        context.Result = new UnauthorizedResult();
    }
}
