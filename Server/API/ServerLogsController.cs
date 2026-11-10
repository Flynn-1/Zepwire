using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;
using Zepwire.Server.Auth;
using Zepwire.Server.Services;

namespace Zepwire.Server.API;

[Route("api/[controller]")]
[ApiController]
public class ServerLogsController : ControllerBase
{
    private readonly ILogsManager _logsManager;
    private readonly ILogger<ServerLogsController> _logger;
    private readonly IDataService _dataService;

    public ServerLogsController(
        ILogsManager logsManager,
        ILogger<ServerLogsController> logger,
        IDataService dataService)
    {
        _logsManager = logsManager;
        _logger = logger;
        _dataService = dataService;
    }

    [ServiceFilter(typeof(ApiAuthorizationFilter))]
    [HttpGet("Download")]
    public async Task<IActionResult> Download()
    {
        var userResult = await _dataService.GetUserByName($"{HttpContext.User.Identity?.Name}");
        if (!userResult.IsSuccess || !userResult.Value.IsServerAdmin)
        {
            return Unauthorized();
        }
        _logger.LogInformation(
            "Downloading server logs. Remote IP: {ip}",
            HttpContext.Connection.RemoteIpAddress);

        var zipFile = await _logsManager.ZipAllLogs();

        Response.OnCompleted(() =>
        {
            if (zipFile.Directory is null)
            {
                return Task.CompletedTask;
            }

            zipFile.Directory.Delete(true);
            return Task.CompletedTask;
        });

        return File(zipFile.OpenRead(), "application/octet-stream", zipFile.Name);
    }

    [ServiceFilter(typeof(ApiAuthorizationFilter))]
    [HttpGet("Query")]
    public async Task<ActionResult<IEnumerable<string>>> Query(
        [FromQuery] DateTimeOffset fromDate,
        [FromQuery] DateTimeOffset toDate,
        [FromQuery] string? messageFilter = null,
        [FromQuery] LogLevel? logLevel = null)
    {
        var userResult = await _dataService.GetUserByName($"{HttpContext.User.Identity?.Name}");
        if (!userResult.IsSuccess || !userResult.Value.IsServerAdmin)
        {
            return Unauthorized();
        }

        var logLines = new List<string>();
        var logsAsync = _logsManager.GetLogs(fromDate, toDate, messageFilter ?? string.Empty, logLevel);

        await foreach (var line in logsAsync)
        {
            logLines.Add(line);
        }

        return Ok(logLines);
    }

    [ServiceFilter(typeof(ApiAuthorizationFilter))]
    [HttpDelete("Clear")]
    public async Task<IActionResult> Clear()
    {
        await _logsManager.DeleteLogs();
        return Ok(new { Message = "Logs cleared successfully." });
    }
}
