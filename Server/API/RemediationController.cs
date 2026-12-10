using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Zepwire.Server.Auth;
using Zepwire.Server.Data;
using Zepwire.Server.Extensions;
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

    private bool IsAuthorizedForOrganization(string orgId)
    {
        return Request.Headers.TryGetOrganizationId(out var authorizedOrgId) &&
               !string.IsNullOrWhiteSpace(authorizedOrgId) &&
               string.Equals(orgId, authorizedOrgId, StringComparison.Ordinal);
    }

    [HttpGet("{orgId}")]
    [RequiresPermission("remediation:view")]
    public async Task<IActionResult> GetPolicies(string orgId)
    {
        if (!IsAuthorizedForOrganization(orgId)) return Forbid();

        var policies = await _dbContext.RemediationPolicies
            .Where(x => x.OrganizationID == orgId)
            .ToListAsync();
        return Ok(policies);
    }

    [HttpPost("{orgId}")]
    [RequiresPermission("remediation:edit")]
    public async Task<IActionResult> CreatePolicy(string orgId, [FromBody] RemediationPolicy policy)
    {
        if (!IsAuthorizedForOrganization(orgId)) return Forbid();

        if (policy.SavedScriptId != Guid.Empty)
        {
            var scriptBelongsToOrg = await _dbContext.SavedScripts
                .AsNoTracking()
                .AnyAsync(s => s.Id == policy.SavedScriptId && s.OrganizationID == orgId);
            if (!scriptBelongsToOrg)
            {
                return Forbid("SavedScriptId does not belong to the target organization.");
            }
        }

        policy.ID = Guid.NewGuid().ToString();
        policy.OrganizationID = orgId;

        await _dbContext.RemediationPolicies.AddAsync(policy);
        await _dbContext.SaveChangesAsync();

        return Ok(policy);
    }

    [HttpDelete("{orgId}/{policyId}")]
    [RequiresPermission("remediation:delete")]
    public async Task<IActionResult> DeletePolicy(string orgId, string policyId)
    {
        if (!IsAuthorizedForOrganization(orgId)) return Forbid();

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
