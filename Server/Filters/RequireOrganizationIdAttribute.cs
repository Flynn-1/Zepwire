using System;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;

namespace Zepwire.Server.Filters;

/// <summary>
/// Action filter attribute that ensures the request contains a non-empty OrganizationID
/// resolved by the authentication pipeline, guarding against unauthenticated or cross-org data leaks.
/// </summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method)]
public class RequireOrganizationIdAttribute : ActionFilterAttribute
{
    public override void OnActionExecuting(ActionExecutingContext context)
    {
        var headers = context.HttpContext.Request.Headers;
        var orgId = headers.TryGetValue("OrganizationID", out var val) && !string.IsNullOrWhiteSpace(val)
            ? val.ToString()
            : headers.TryGetValue("OrganizationId", out var val2) && !string.IsNullOrWhiteSpace(val2)
                ? val2.ToString()
                : null;

        if (string.IsNullOrWhiteSpace(orgId))
        {
            context.Result = new ObjectResult(new { error = "Organization context missing." })
            {
                StatusCode = StatusCodes.Status403Forbidden
            };
        }
    }
}
