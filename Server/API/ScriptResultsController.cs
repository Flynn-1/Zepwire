using Zepwire.Shared.Extensions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Zepwire.Server.Auth;
using Zepwire.Server.Extensions;
using Zepwire.Server.Services;
using Zepwire.Shared.Dtos;
using System.Net;
using System.Text;

namespace Zepwire.Server.API;

[Route("api/[controller]")]
[ApiController]
public class ScriptResultsController : ControllerBase
{
    private readonly IDataService _dataService;
    private readonly IEmailSenderEx _emailSender;
    private readonly ILogger<ScriptResultsController> _logger;

    public ScriptResultsController(
        IDataService dataService, 
        IEmailSenderEx emailSenderEx,
        ILogger<ScriptResultsController> logger)
    {
        _dataService = dataService;
        _emailSender = emailSenderEx;
        _logger = logger;
    }

    [HttpGet]
    [ServiceFilter(typeof(ApiAuthorizationFilter))]
    [RequiresPermission("scripts:view")]
    public ActionResult DownloadAll()
    {
        if (!Request.Headers.TryGetOrganizationId(out var orgId))
        {
            return Unauthorized();
        }

        var commandResults = _dataService.GetAllCommandResults(orgId);
        var content = System.Text.Json.JsonSerializer.Serialize(commandResults);
        return File(Encoding.UTF8.GetBytes(content), "application/octet-stream", "ScriptHistory.json");       
    }

    [HttpGet("history")]
    [ServiceFilter(typeof(ApiAuthorizationFilter))]
    [RequiresPermission("scripts:view")]
    public async Task<ActionResult<IEnumerable<object>>> GetHistory()
    {
        var userResult = await _dataService.GetUserByName($"{User.Identity?.Name}");
        if (!userResult.IsSuccess)
        {
            return Unauthorized();
        }

        var orgId = Request.Headers.TryGetOrganizationId(out var headerOrgId) && !string.IsNullOrWhiteSpace(headerOrgId)
            ? headerOrgId
            : userResult.Value.OrganizationID;

        var orgUsers = await _dataService.GetAllUsersInOrganization(orgId);
        var usernameToEmail = orgUsers
            .Where(u => !string.IsNullOrWhiteSpace(u.UserName) && !string.IsNullOrWhiteSpace(u.Email))
            .GroupBy(u => u.UserName!, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.First().Email!, StringComparer.OrdinalIgnoreCase);

        if (!string.IsNullOrWhiteSpace(userResult.Value.UserName) && !string.IsNullOrWhiteSpace(userResult.Value.Email))
        {
            usernameToEmail[userResult.Value.UserName] = userResult.Value.Email;
        }

        var commandResults = _dataService.GetAllCommandResults(orgId);
        var response = commandResults.Select(x => new
        {
            x.ID,
            x.DeviceID,
            x.HadErrors,
            x.TimeStamp,
            x.RunTime,
            SenderUserName = !string.IsNullOrWhiteSpace(x.SenderUserName) && usernameToEmail.TryGetValue(x.SenderUserName, out var resolvedEmail)
                ? resolvedEmail
                : x.SenderUserName,
            x.SavedScriptId,
            x.StandardOutput,
            x.ErrorOutput,
            x.ScriptInput
        }).Take(200);

        return Ok(response);
    }

    [HttpGet("{scriptId}")]
    [ServiceFilter(typeof(ApiAuthorizationFilter))]
    [RequiresPermission("scripts:view")]
    public async Task<ActionResult<FileResult>> DownloadResults(string scriptId)
    {
        if (!Request.Headers.TryGetOrganizationId(out var orgId))
        {
            return Unauthorized();
        }

        var commandResult = await _dataService.GetScriptResult(scriptId, orgId);
        if (!commandResult.IsSuccess)
        {
            return NotFound();
        }
        var content = System.Text.Json.JsonSerializer.Serialize(commandResult.Value);
        return File(Encoding.UTF8.GetBytes(content), "application/octet-stream", "ScriptResults.json");
    }


    [HttpPost]
    [ServiceFilter(typeof(ExpiringTokenFilter))]
    public async Task<ActionResult<ScriptResultResponse>> Post([FromBody] ScriptResultDto result)
    {
        if (string.IsNullOrWhiteSpace(result?.DeviceID))
        {
            return BadRequest("DeviceID is required.");
        }

        if (HttpContext.Items.TryGetValue("ExpiringTokenContext", out var ctxObj) &&
            ctxObj is ExpiringTokenContext tokenCtx &&
            !string.IsNullOrWhiteSpace(tokenCtx.DeviceId) &&
            !string.Equals(tokenCtx.DeviceId, result.DeviceID, StringComparison.OrdinalIgnoreCase))
        {
            return Forbid();
        }

        if (Request.Headers.TryGetOrganizationId(out var callerOrgId) && !string.IsNullOrWhiteSpace(callerOrgId))
        {
            var devCheck = await _dataService.GetDevice(callerOrgId, result.DeviceID);
            if (!devCheck.IsSuccess)
            {
                return Forbid();
            }
        }
        else if (HttpContext.Items.TryGetValue("ExpiringTokenContext", out _) == false)
        {
            return Unauthorized();
        }

        var scriptResult = await _dataService.AddScriptResult(result);

        if (!scriptResult.IsSuccess)
        {
            _logger.LogResult(scriptResult);
            return BadRequest();
        }

        var errorOut = result.ErrorOutput ?? Array.Empty<string>();

        if (result.HadErrors && result.SavedScriptId.HasValue)
        {
            var savedScriptResult = await _dataService.GetSavedScript(result.SavedScriptId.Value);
            if (!savedScriptResult.IsSuccess)
            {
                return NotFound();
            }

            var savedScript = savedScriptResult.Value;
            var deviceResult = await _dataService.GetDevice(
                result.DeviceID, 
                query => query.Include(x => x.DeviceGroup));

            if (!deviceResult.IsSuccess)
            {
                return NotFound();
            }

            var device = deviceResult.Value;

            if (savedScript.GenerateAlertOnError)
            {
                await _dataService.AddAlert(result.DeviceID,
                    savedScript.OrganizationID ?? device.OrganizationID,
                    $"Alert triggered while running script {savedScript.Name}.",
                    string.Join("\n", errorOut));
            }

            if (savedScript.SendEmailOnError)
            {

                if (!string.IsNullOrWhiteSpace(savedScript.SendErrorEmailTo))
                {
                    await _emailSender.SendEmailAsync(savedScript.SendErrorEmailTo,
                        "Script Run Alert",
                        $"An alert was triggered while running script {WebUtility.HtmlEncode(savedScript.Name)} on device {WebUtility.HtmlEncode(device.DeviceName)}. <br /><br />" +
                            $"Device ID: {WebUtility.HtmlEncode(device.ID)} <br /> " +
                            $"Device Name: {WebUtility.HtmlEncode(device.DeviceName)} <br /> " +
                            $"Device Alias: {WebUtility.HtmlEncode(device.Alias)} <br /> " +
                            $"Device Group (if any): {WebUtility.HtmlEncode(device.DeviceGroup?.Name)} <br /> " +

                            $"Error Output: <br /> <br /> " +
                            $"{string.Join("<br /> <br />", errorOut.Select(WebUtility.HtmlEncode))}");
                }
            }
        }

        if (result.ScriptRunId.HasValue)
        {
            await _dataService.AddScriptResultToScriptRun(scriptResult.Value.ID, result.ScriptRunId.Value);
        }

        return new ScriptResultResponse()
        {
            Id = scriptResult.Value.ID
        };
    }
}
