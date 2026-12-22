using Microsoft.AspNetCore.Authorization;
using Zepwire.Server.Models;
using Zepwire.Server.Services;
using System.Security.Principal;

namespace Zepwire.Server.Auth;

public class TwoFactorRequiredHandler(
    IHttpContextAccessor _contextAccessor,
    IDataService _dataService) : AuthorizationHandler<TwoFactorRequiredRequirement>
{
    protected override async Task HandleRequirementAsync(AuthorizationHandlerContext context, TwoFactorRequiredRequirement requirement)
    {
        var path = _contextAccessor.HttpContext?.Request.Path ?? "";
        if (path.StartsWithSegments("/Account/Manage") ||
            path.StartsWithSegments("/api/Login/TwoFactorSetup") ||
            path.StartsWithSegments("/api/Login/TwoFactorEnable") ||
            path.StartsWithSegments("/api/Login/TwoFactorMethods") ||
            path.StartsWithSegments("/api/Login/SendEmailTwoFactorCode") ||
            path.StartsWithSegments("/api/Login/VerifyEmailTwoFactor") ||
            path.StartsWithSegments("/api/Login/PasskeyRegisterOptions") ||
            path.StartsWithSegments("/api/Login/PasskeyRegisterComplete") ||
            path.StartsWithSegments("/api/Login/Me") ||
            path.StartsWithSegments("/api/Login/Logout"))
        {
            context.Succeed(requirement);
            return;
        }

        if (context.User?.Identity is { } identity &&
            identity.IsAuthenticated &&
            identity.Name is not null)
        {
            var settings = await _dataService.GetSettings();
            var require2Fa = settings.Require2FA;

            var userResult = await _dataService.GetUserByName(identity.Name);
            if (!userResult.IsSuccess || userResult.Value == null)
            {
                context.Fail();
                return;
            }

            if (!require2Fa && !string.IsNullOrEmpty(userResult.Value.OrganizationID))
            {
                var effectivePolicy = await _dataService.GetEffectiveAuthPolicy(userResult.Value.OrganizationID, userResult.Value.Id);
                require2Fa = effectivePolicy.Require2FA;
            }

            if (require2Fa && !userResult.Value.TwoFactorEnabled)
            {
                context.Fail();
                return;
            }

            context.Succeed(requirement);
            return;
        }

        context.Fail();
    }
}
