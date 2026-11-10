using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Zepwire.Server.Services;

namespace Zepwire.Server.Filters;

internal class ViewerAuthorizationFilter(
    IOtpProvider _otpProvider,
    IRemoteControlSessionCache _sessionCache):  IAsyncAuthorizationFilter
{
    public Task OnAuthorizationAsync(AuthorizationFilterContext context)
    {
        if (IsAuthorized(context))
        {
            return Task.CompletedTask;
        }

        context.Result = new RedirectResult("/Account/Login");
        return Task.CompletedTask;
    }

    private bool IsAuthorized(AuthorizationFilterContext context)
    {
        if (context.HttpContext.User.Identity?.IsAuthenticated == true)
        {
            return true;
        }

        string? otpValue = null;
        if (context.HttpContext.Request.Headers.TryGetValue("X-Viewer-OTP", out var headerOtp) && !string.IsNullOrWhiteSpace(headerOtp))
        {
            otpValue = headerOtp.ToString();
        }
        else if (context.HttpContext.Request.Query.TryGetValue("otp", out var queryOtp))
        {
            otpValue = queryOtp.ToString();
        }

        if (!string.IsNullOrWhiteSpace(otpValue) && _otpProvider.Exists(otpValue))
        {
            var sessionIdVal = context.HttpContext.Request.Headers.TryGetValue("X-Viewer-SessionID", out var hSess)
                ? hSess.ToString()
                : (context.HttpContext.Request.Query.TryGetValue("sessionId", out var qSess) ? qSess.ToString() : null);

            if (!string.IsNullOrWhiteSpace(sessionIdVal) &&
                _sessionCache.TryGetValue(sessionIdVal, out var session) &&
                !string.IsNullOrWhiteSpace(session.DeviceId))
            {
                if (session.RequireAuthentication)
                {
                    return false;
                }
                return _otpProvider.OtpMatchesDevice(otpValue, session.DeviceId);
            }

            return true;
        }

        return false;
    }
}
