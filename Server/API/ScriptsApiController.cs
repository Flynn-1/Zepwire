using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Zepwire.Server.Auth;
using Zepwire.Server.Hubs;
using Zepwire.Server.Services;
using Zepwire.Shared.Entities;
using Zepwire.Shared.Enums;
using Zepwire.Shared.Utilities;
using RatePolicyNames = Zepwire.Server.RateLimiting.PolicyNames;

using Zepwire.Server.Extensions;

namespace Zepwire.Server.API;

[ServiceFilter(typeof(ApiAuthorizationFilter))]
[ApiController]
[Route("api/[controller]")]
public class ScriptsApiController : ControllerBase
{
    private readonly IDataService _dataService;
    private readonly IAgentHubSessionCache _serviceSessionCache;
    private readonly ICircuitConnection _circuitConnection;
    private readonly ILogger<ScriptsApiController> _logger;

    public ScriptsApiController(
        IDataService dataService,
        IAgentHubSessionCache serviceSessionCache,
        ICircuitConnection circuitConnection,
        ILogger<ScriptsApiController> logger)
    {
        _dataService = dataService;
        _serviceSessionCache = serviceSessionCache;
        _circuitConnection = circuitConnection;
        _logger = logger;
    }

    [HttpGet]
    [RequiresPermission("scripts:view")]
    public async Task<ActionResult<IEnumerable<SavedScript>>> GetSavedScripts()
    {
        var userResult = await _dataService.GetUserByName($"{User.Identity?.Name}");
        if (!userResult.IsSuccess)
        {
            return Unauthorized();
        }

        var orgId = Request.Headers.TryGetOrganizationId(out var headerOrgId) && !string.IsNullOrWhiteSpace(headerOrgId)
            ? headerOrgId
            : userResult.Value.OrganizationID;

        var scripts = await _dataService.GetSavedScriptsWithoutContent(userResult.Value.Id, orgId);
        return Ok(scripts);
    }

    [HttpGet("{scriptId}")]
    [RequiresPermission("scripts:view")]
    public async Task<ActionResult<SavedScript>> GetSavedScript(Guid scriptId)
    {
        var userResult = await _dataService.GetUserByName($"{User.Identity?.Name}");
        if (!userResult.IsSuccess)
        {
            return Unauthorized();
        }

        var result = await _dataService.GetSavedScript(userResult.Value.Id, scriptId);
        if (!result.IsSuccess)
        {
            return NotFound();
        }

        return Ok(result.Value);
    }

    [HttpPost]
    [RequiresPermission("scripts:create")]
    public async Task<IActionResult> SaveSavedScript([FromBody] SavedScript script)
    {
        var userResult = await _dataService.GetUserByName($"{User.Identity?.Name}");
        if (!userResult.IsSuccess)
        {
            return Unauthorized();
        }

        if (userResult.Value.IsL1Technician)
        {
            return Forbid();
        }

        // Set creator if new
        if (script.Id == Guid.Empty)
        {
            script.CreatorId = userResult.Value.Id;
            script.OrganizationID = userResult.Value.OrganizationID;
        }
        else
        {
            var existingResult = await _dataService.GetSavedScript(userResult.Value.Id, script.Id);
            if (!existingResult.IsSuccess || existingResult.Value is null)
            {
                return NotFound();
            }

            var existing = existingResult.Value;
            if (!userResult.Value.IsServerAdmin &&
                !string.Equals(existing.OrganizationID, userResult.Value.OrganizationID, StringComparison.Ordinal))
            {
                return Forbid("Cannot modify scripts belonging to another organization.");
            }

            if (existing.CreatorId != userResult.Value.Id && !userResult.Value.IsAdministrator && !userResult.Value.IsServerAdmin)
            {
                return Forbid("You can't modify other people's scripts.");
            }

            script.CreatorId = existing.CreatorId;
            script.OrganizationID = existing.OrganizationID;
        }

        var saveResult = await _dataService.AddOrUpdateSavedScript(script, userResult.Value.Id);
        if (!saveResult.IsSuccess)
        {
            return Forbid(saveResult.Reason);
        }
        return Ok(new { Message = "Script saved successfully." });
    }

    [HttpDelete("{scriptId}")]
    [RequiresPermission("scripts:delete")]
    public async Task<IActionResult> DeleteSavedScript(Guid scriptId)
    {
        var userResult = await _dataService.GetUserByName($"{User.Identity?.Name}");
        if (!userResult.IsSuccess)
        {
            return Unauthorized();
        }

        if (userResult.Value.IsL1Technician)
        {
            return Forbid();
        }

        var scriptResult = await _dataService.GetSavedScript(userResult.Value.Id, scriptId);
        if (!scriptResult.IsSuccess)
        {
            return NotFound();
        }

        if (scriptResult.Value.CreatorId != userResult.Value.Id && !userResult.Value.IsAdministrator)
        {
            return Forbid("You can't delete other people's scripts.");
        }

        await _dataService.DeleteSavedScript(scriptId);
        return Ok(new { Message = "Script deleted successfully." });
    }

    [HttpPost("run")]
    [EnableRateLimiting(RatePolicyNames.Scripting)]
    [RequiresPermission("scripts:run")]
    public async Task<IActionResult> RunScript([FromBody] RunScriptRequest request)
    {
        var userResult = await _dataService.GetUserByName($"{User.Identity?.Name}");
        if (!userResult.IsSuccess)
        {
            return Unauthorized();
        }

        if (userResult.Value.IsL1Technician)
        {
            return Forbid();
        }

        var scriptResult = await _dataService.GetSavedScript(userResult.Value.Id, request.ScriptId);
        if (!scriptResult.IsSuccess)
        {
            return BadRequest("Selected script not found.");
        }

        var devices = _dataService.GetDevicesForUser(userResult.Value.UserName ?? "");
        var deviceIdsFromGroups = devices
            .Where(x => request.DeviceGroupIds.Contains(x.DeviceGroupID!))
            .Select(x => x.ID);

        var allSelectedDeviceIds = request.DeviceIds
            .Concat(deviceIdsFromGroups)
            .Distinct()
            .ToArray();

        var filteredDevices = _dataService.FilterDeviceIdsByUserPermission(allSelectedDeviceIds, userResult.Value);
        var onlineDevices = _serviceSessionCache.FilterDevicesByOnlineStatus(filteredDevices, true);

        var scriptRun = new ScriptRun()
        {
            OrganizationID = userResult.Value.OrganizationID,
            RunAt = Time.Now,
            SavedScriptId = request.ScriptId,
            RunOnNextConnect = request.RunOnNextConnect,
            InputType = ScriptInputType.OneTimeScript,
            Initiator = !string.IsNullOrWhiteSpace(userResult.Value.Email) ? userResult.Value.Email : (userResult.Value.UserName ?? "")
        };

        if (request.RunOnNextConnect)
        {
            scriptRun.Devices = _dataService.GetDevices(filteredDevices);
        }
        else
        {
            scriptRun.Devices = _dataService.GetDevices(onlineDevices);
        }

        await _dataService.AddScriptRun(scriptRun);

        _circuitConnection.SetUser(userResult.Value);
        if (!string.IsNullOrWhiteSpace(request.ViewerConnectionId))
        {
            _circuitConnection.ConnectionId = request.ViewerConnectionId;
        }
        await _circuitConnection.RunScript(onlineDevices, request.ScriptId, scriptRun.Id, ScriptInputType.OneTimeScript, false, request.RunAsSystem);

        return Ok(new { 
            Message = $"Created script run for {scriptRun.Devices.Count} devices.",
            OnlineCount = onlineDevices.Count()
        });
    }

    [HttpGet("schedules")]
    [RequiresPermission("scripts:view")]
    public async Task<ActionResult<IEnumerable<object>>> GetSchedules()
    {
        var userResult = await _dataService.GetUserByName($"{User.Identity?.Name}");
        if (!userResult.IsSuccess)
        {
            return Unauthorized();
        }

        var orgId = Request.Headers.TryGetOrganizationId(out var headerOrgId) && !string.IsNullOrWhiteSpace(headerOrgId)
            ? headerOrgId
            : userResult.Value.OrganizationID;

        var schedules = await _dataService.GetScriptSchedules(orgId);
        var response = schedules.Select(x => new
        {
            x.Id,
            x.Name,
            x.Interval,
            x.StartAt,
            x.NextRun,
            x.LastRun,
            x.CreatedAt,
            x.CreatorId,
            CreatorName = !string.IsNullOrWhiteSpace(x.Creator?.Email) ? x.Creator.Email : x.Creator?.UserName,
            x.SavedScriptId,
            x.RunOnNextConnect,
            DeviceIds = x.Devices.Select(d => d.ID).ToArray(),
            DeviceGroupIds = x.DeviceGroups.Select(g => g.ID).ToArray()
        });
        return Ok(response);
    }

    [HttpPost("schedules")]
    [RequiresPermission("scripts:create")]
    public async Task<IActionResult> SaveSchedule([FromBody] SaveScheduleRequest request)
    {
        var userResult = await _dataService.GetUserByName($"{User.Identity?.Name}");
        if (!userResult.IsSuccess)
        {
            return Unauthorized();
        }

        if (userResult.Value.IsL1Technician)
        {
            return Forbid();
        }

        var orgId = Request.Headers.TryGetOrganizationId(out var headerOrgId) && !string.IsNullOrWhiteSpace(headerOrgId)
            ? headerOrgId
            : userResult.Value.OrganizationID;

        ScriptSchedule schedule;
        if (request.Id == 0)
        {
            schedule = new ScriptSchedule
            {
                CreatedAt = Time.Now,
                CreatorId = userResult.Value.Id,
                OrganizationID = orgId,
                Name = request.Name
            };
        }
        else
        {
            var schedules = await _dataService.GetScriptSchedules(orgId);
            var existing = schedules.FirstOrDefault(x => x.Id == request.Id);
            if (existing == null)
            {
                return NotFound();
            }

            schedule = existing;
        }

        schedule.Name = request.Name;
        schedule.StartAt = request.StartAt;
        schedule.Interval = request.Interval;
        schedule.SavedScriptId = request.SavedScriptId;
        schedule.RunOnNextConnect = request.RunOnNextConnect;
        schedule.NextRun = request.StartAt;

        var allDevices = _dataService.GetDevicesForOrganization(orgId);
        var allGroups = _dataService.GetDeviceGroupsForOrganization(orgId);

        schedule.Devices = allDevices.Where(x => request.DeviceIds.Contains(x.ID)).ToList();
        schedule.DeviceGroups = allGroups.Where(x => request.DeviceGroupIds.Contains(x.ID)).ToList();

        await _dataService.AddOrUpdateScriptSchedule(schedule);
        return Ok(new { Message = "Schedule saved successfully." });
    }

    [HttpDelete("schedules/{id}")]
    [RequiresPermission("scripts:delete")]
    public async Task<IActionResult> DeleteSchedule(int id)
    {
        var userResult = await _dataService.GetUserByName($"{User.Identity?.Name}");
        if (!userResult.IsSuccess)
        {
            return Unauthorized();
        }

        if (userResult.Value.IsL1Technician)
        {
            return Forbid();
        }

        var orgId = Request.Headers.TryGetOrganizationId(out var headerOrgId) && !string.IsNullOrWhiteSpace(headerOrgId)
            ? headerOrgId
            : userResult.Value.OrganizationID;

        var schedules = await _dataService.GetScriptSchedules(orgId);
        var existing = schedules.FirstOrDefault(x => x.Id == id);
        if (existing == null)
        {
            return NotFound();
        }

        if (existing.CreatorId != userResult.Value.Id && !userResult.Value.IsAdministrator)
        {
            return Forbid("You can't delete other people's schedules.");
        }

        await _dataService.DeleteScriptSchedule(id);
        return Ok(new { Message = "Schedule deleted successfully." });
    }

    [HttpGet("device-groups")]
    [RequiresPermission("inventory:view")]
    public async Task<ActionResult<IEnumerable<DeviceGroup>>> GetDeviceGroups()
    {
        var userResult = await _dataService.GetUserByName($"{User.Identity?.Name}");
        if (!userResult.IsSuccess)
        {
            return Unauthorized();
        }

        var orgId = Request.Headers.TryGetOrganizationId(out var headerOrgId) && !string.IsNullOrWhiteSpace(headerOrgId)
            ? headerOrgId
            : userResult.Value.OrganizationID;

        var groups = _dataService.GetDeviceGroupsForOrganization(orgId);
        return Ok(groups);
    }

    [HttpGet("devices")]
    [RequiresPermission("inventory:view")]
    public async Task<ActionResult<IEnumerable<Device>>> GetDevices()
    {
        var userResult = await _dataService.GetUserByName($"{User.Identity?.Name}");
        if (!userResult.IsSuccess)
        {
            return Unauthorized();
        }

        var orgId = Request.Headers.TryGetOrganizationId(out var headerOrgId) && !string.IsNullOrWhiteSpace(headerOrgId)
            ? headerOrgId
            : userResult.Value.OrganizationID;

        var devices = _dataService.GetDevicesForOrganization(orgId).OrderBy(x => x.DeviceName);
        return Ok(devices);
    }

    public class RunScriptRequest
    {
        public Guid ScriptId { get; set; }
        public string[] DeviceIds { get; set; } = Array.Empty<string>();
        public string[] DeviceGroupIds { get; set; } = Array.Empty<string>();
        public bool RunOnNextConnect { get; set; }
        public bool RunAsSystem { get; set; } = false;
        /// <summary>Optional: SignalR ViewerHub connection ID of the requesting user, used to stream live output back to the React UI.</summary>
        public string? ViewerConnectionId { get; set; }
    }

    public class SaveScheduleRequest
    {
        public int Id { get; set; }
        public string Name { get; set; } = string.Empty;
        public DateTimeOffset StartAt { get; set; }
        public RepeatInterval Interval { get; set; }
        public Guid SavedScriptId { get; set; }
        public string[] DeviceIds { get; set; } = Array.Empty<string>();
        public string[] DeviceGroupIds { get; set; } = Array.Empty<string>();
        public bool RunOnNextConnect { get; set; }
    }
}
