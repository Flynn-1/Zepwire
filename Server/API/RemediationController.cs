using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Zepwire.Server.Auth;
using Zepwire.Server.Data;
using Zepwire.Shared.Entities;

namespace Zepwire.Server.API;

[ServiceFilter(typeof(ApiAuthorizationFilter))]
[ApiController]
[Route("api/[controller]")]
public class RemediationController : ControllerBase
{
    private readonly AppDb _dbContext;

    public RemediationController(AppDb dbContext)
    {
        _dbContext = dbContext;
    }

    [HttpGet("{orgId}")]
    [RequiresPermission("remediation:view")]
    public async Task<IActionResult> GetPolicies(string orgId)
    {
        var policies = await _dbContext.RemediationPolicies
            .Where(x => x.OrganizationID == orgId)
            .ToListAsync();
        return Ok(policies);
    }

    [HttpPost("{orgId}")]
    [RequiresPermission("remediation:edit")]
    public async Task<IActionResult> CreatePolicy(string orgId, [FromBody] RemediationPolicy policy)
    {
        policy.OrganizationID = orgId;
        
        await _dbContext.RemediationPolicies.AddAsync(policy);
        await _dbContext.SaveChangesAsync();

        return Ok(policy);
    }

    [HttpDelete("{orgId}/{policyId}")]
    [RequiresPermission("remediation:delete")]
    public async Task<IActionResult> DeletePolicy(string orgId, string policyId)
    {
        var policy = await _dbContext.RemediationPolicies
            .FirstOrDefaultAsync(x => x.ID == policyId && x.OrganizationID == orgId);

        if (policy == null)
        {
            return NotFound();
        }

        _dbContext.RemediationPolicies.Remove(policy);
        await _dbContext.SaveChangesAsync();

        return Ok();
    }
}
