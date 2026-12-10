using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Zepwire.Server.Auth;
using Zepwire.Server.Data;
using Zepwire.Server.Extensions;
using Zepwire.Shared.Entities;

namespace Zepwire.Server.API;

[Route("api/[controller]")]
[ApiController]
public class ActivitiesController : ControllerBase
{
    private readonly IAppDbFactory _appDbFactory;

    public ActivitiesController(IAppDbFactory appDbFactory)
    {
        _appDbFactory = appDbFactory;
    }

    [HttpGet]
    [ServiceFilter(typeof(ApiAuthorizationFilter))]
    [RequiresPermission("audit-logs:view")]
    public IActionResult Get([FromQuery] bool? userOnly = null)
    {
        string? orgId = null;
        if (!Request.Headers.TryGetOrganizationId(out orgId) || string.IsNullOrWhiteSpace(orgId))
        {
            if (User.Identity?.IsAuthenticated == true && !string.IsNullOrWhiteSpace(User.Identity.Name))
            {
                using var db = _appDbFactory.GetContext();
                var caller = db.Users.FirstOrDefault(u => u.UserName == User.Identity.Name || u.Email == User.Identity.Name);
                if (caller != null && !string.IsNullOrWhiteSpace(caller.OrganizationID))
                {
                    orgId = caller.OrganizationID;
                }
            }
            if (string.IsNullOrWhiteSpace(orgId))
            {
                using var db = _appDbFactory.GetContext();
                var defaultOrg = db.Organizations.FirstOrDefault();
                orgId = defaultOrg?.ID;
            }
        }

        if (string.IsNullOrWhiteSpace(orgId))
            return Unauthorized();

        using var _dbContext = _appDbFactory.GetContext();
        var query = _dbContext.Activities
            .AsNoTracking()
            .Where(a => a.OrganizationID == orgId);

        if (userOnly == true)
        {
            var currentUserName = User.Identity?.Name;
            var currentUser = !string.IsNullOrWhiteSpace(currentUserName)
                ? _dbContext.Users.FirstOrDefault(u => u.UserName == currentUserName || u.Email == currentUserName)
                : null;

            var userEmail = currentUser?.Email ?? currentUserName;
            var userName = currentUser?.UserOptions?.DisplayName ?? currentUser?.UserName ?? currentUserName;

            if (!string.IsNullOrWhiteSpace(userEmail))
            {
                var lowerEmail = userEmail.ToLower();
                var lowerName = userName?.ToLower() ?? lowerEmail;

                query = query.Where(a =>
                    (a.ActorEmail != null && a.ActorEmail.ToLower() == lowerEmail) ||
                    (a.EntityName != null && (a.EntityName.ToLower() == lowerEmail || a.EntityName.ToLower() == lowerName)) ||
                    (a.Text != null && (a.Text.ToLower().Contains(lowerEmail) || a.Text.ToLower().Contains(lowerName)))
                );
            }
        }

        var activities = query
            .OrderByDescending(a => a.CreatedAt)
            .Take(250)
            .ToList();

        return Ok(activities);
    }

    [HttpPost]
    [ServiceFilter(typeof(ApiAuthorizationFilter))]
    [RequiresPermission("inventory:edit")]
    public async Task<IActionResult> Post([FromBody] Activity activity)
    {
        string? orgId = null;
        if (!Request.Headers.TryGetOrganizationId(out orgId) || string.IsNullOrWhiteSpace(orgId))
        {
            if (User.Identity?.IsAuthenticated == true && !string.IsNullOrWhiteSpace(User.Identity.Name))
            {
                using var db = _appDbFactory.GetContext();
                var caller = db.Users.FirstOrDefault(u => u.UserName == User.Identity.Name || u.Email == User.Identity.Name);
                if (caller != null && !string.IsNullOrWhiteSpace(caller.OrganizationID))
                {
                    orgId = caller.OrganizationID;
                }
            }
            if (string.IsNullOrWhiteSpace(orgId))
            {
                using var db = _appDbFactory.GetContext();
                var defaultOrg = db.Organizations.FirstOrDefault();
                orgId = defaultOrg?.ID;
            }
        }

        if (string.IsNullOrWhiteSpace(orgId))
            return Unauthorized();

        activity.OrganizationID = orgId;
        activity.CreatedAt = DateTime.UtcNow;

        using var _dbContext = _appDbFactory.GetContext();
        
        if (User.Identity?.IsAuthenticated == true && !string.IsNullOrWhiteSpace(User.Identity.Name))
        {
            var user = _dbContext.Users.FirstOrDefault(u => u.UserName == User.Identity.Name || u.Email == User.Identity.Name);
            if (user != null)
            {
                activity.ActorEmail = user.Email;
                activity.ActorName = user.UserOptions?.DisplayName ?? user.UserName ?? user.Email;
            }
        }

        if (string.IsNullOrWhiteSpace(activity.ActorEmail) && !string.IsNullOrWhiteSpace(User.Identity?.Name))
        {
            activity.ActorEmail = User.Identity.Name;
        }

        _dbContext.Activities.Add(activity);

        // 90-Day Industry Standard Retention Policy: Auto-purge logs older than 90 days
        var retentionCutoff = DateTime.UtcNow.AddDays(-90);
        var expiredLogs = _dbContext.Activities
            .Where(a => a.OrganizationID == orgId && a.CreatedAt < retentionCutoff)
            .ToList();
        if (expiredLogs.Any())
        {
            _dbContext.Activities.RemoveRange(expiredLogs);
        }

        await _dbContext.SaveChangesAsync();

        return Ok(activity);
    }

    [HttpDelete("Before")]
    [ServiceFilter(typeof(ApiAuthorizationFilter))]
    [RequiresPermission("audit-logs:export")]
    public async Task<IActionResult> DeleteBefore([FromQuery] DateTime date)
    {
        if (!Request.Headers.TryGetOrganizationId(out var orgId))
            return Unauthorized();

        // ensure UTC
        var cutoffDate = date.ToUniversalTime();

        using var _dbContext = _appDbFactory.GetContext();
        var oldActivities = _dbContext.Activities
            .Where(a => a.OrganizationID == orgId && a.CreatedAt <= cutoffDate)
            .ToList();

        if (oldActivities.Any())
        {
            _dbContext.Activities.RemoveRange(oldActivities);
            await _dbContext.SaveChangesAsync();
        }

        return Ok(new { message = $"Deleted {oldActivities.Count} old activities" });
    }
}
