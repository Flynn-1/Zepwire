using Microsoft.AspNetCore.Mvc;
using Zepwire.Server.Auth;
using Zepwire.Server.Data;
using Zepwire.Server.Extensions;
using Zepwire.Shared.Entities;

namespace Zepwire.Server.API;

[Route("api/[controller]")]
[ApiController]
public class TeamMembersController : ControllerBase
{
    private readonly AppDb _dbContext;

    public TeamMembersController(AppDb dbContext)
    {
        _dbContext = dbContext;
    }

    [HttpGet]
    [ServiceFilter(typeof(ApiAuthorizationFilter))]
    [RequiresPermission("organization")]
    public IActionResult Get()
    {
        if (!Request.Headers.TryGetOrganizationId(out var orgId))
            return Unauthorized();

        var members = _dbContext.TeamMembers
            .Where(m => m.OrganizationID == orgId)
            .OrderByDescending(m => m.CreatedAt)
            .ToList();

        return Ok(members);
    }

    [HttpPost]
    [ServiceFilter(typeof(ApiAuthorizationFilter))]
    [RequiresPermission("organization")]
    public async Task<IActionResult> Post([FromBody] TeamMember member)
    {
        if (!Request.Headers.TryGetOrganizationId(out var orgId))
            return Unauthorized();

        member.OrganizationID = orgId;
        member.CreatedAt = DateTime.UtcNow;

        _dbContext.TeamMembers.Add(member);
        await _dbContext.SaveChangesAsync();

        return Ok(member);
    }
}
