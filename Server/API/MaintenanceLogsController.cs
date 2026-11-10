using Microsoft.AspNetCore.Mvc;
using Zepwire.Server.Auth;
using Zepwire.Server.Data;
using Zepwire.Server.Extensions;
using Zepwire.Shared.Entities;

namespace Zepwire.Server.API;

[Route("api/[controller]")]
[ApiController]
public class MaintenanceLogsController : ControllerBase
{
    private readonly AppDb _dbContext;

    public MaintenanceLogsController(AppDb dbContext)
    {
        _dbContext = dbContext;
    }

    [HttpGet]
    [ServiceFilter(typeof(ApiAuthorizationFilter))]
    public IActionResult Get()
    {
        if (!Request.Headers.TryGetOrganizationId(out var orgId))
            return Unauthorized();

        var logs = _dbContext.MaintenanceLogs
            .Where(l => l.OrganizationID == orgId)
            .OrderByDescending(l => l.CreatedAt)
            .Take(50)
            .ToList();

        return Ok(logs);
    }

    [HttpPost]
    [ServiceFilter(typeof(ApiAuthorizationFilter))]
    public async Task<IActionResult> Post([FromBody] MaintenanceLog log)
    {
        if (!Request.Headers.TryGetOrganizationId(out var orgId))
            return Unauthorized();

        log.OrganizationID = orgId;
        log.CreatedAt = DateTime.UtcNow;

        _dbContext.MaintenanceLogs.Add(log);
        await _dbContext.SaveChangesAsync();

        return Ok(log);
    }
}
