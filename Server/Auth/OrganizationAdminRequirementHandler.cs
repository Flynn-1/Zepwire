using Microsoft.AspNetCore.Authorization;
using Zepwire.Server.Services;

namespace Zepwire.Server.Auth;

public class OrganizationAdminRequirementHandler : AuthorizationHandler<OrganizationAdminRequirement>
{
    private readonly IDataService _dataService;

    public OrganizationAdminRequirementHandler(IDataService dataService)
    {
        _dataService = dataService;
    }

    protected override async Task HandleRequirementAsync(AuthorizationHandlerContext context, OrganizationAdminRequirement requirement)
    {
        if (context.User.Identity?.IsAuthenticated != true ||
            string.IsNullOrWhiteSpace(context.User.Identity.Name))
        {
            context.Fail();
            return;
        }

        var userResult = await _dataService.GetUserByName(context.User.Identity.Name);
        if (!userResult.IsSuccess || userResult.Value == null)
        {
            context.Fail();
            return;
        }

        var user = userResult.Value;
        var role = user.UserOptions?.Role ?? "";
        bool isAdmin = user.IsAdministrator || 
                       user.IsServerAdmin || 
                       role.Equals("System Administrator", StringComparison.OrdinalIgnoreCase) || 
                       role.Equals("IT Administrator", StringComparison.OrdinalIgnoreCase);

        if (!isAdmin)
        {
            context.Fail();
            return;
        }

        context.Succeed(requirement);
    }
}
