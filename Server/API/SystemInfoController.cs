using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Zepwire.Server.Services;
using Zepwire.Shared.Utilities;

namespace Zepwire.Server.API;

[ApiController]
[Route("api/[controller]")]
public class SystemInfoController : ControllerBase
{
    private readonly IDataService _dataService;

    public SystemInfoController(IDataService dataService)
    {
        _dataService = dataService;
    }

    [HttpGet("Version")]
    [AllowAnonymous]
    public ContentResult GetVersion()
    {
        return Content(AppVersionHelper.GetAppVersion(), "text/plain");
    }

    [HttpGet("Motd")]
    [AllowAnonymous]
    public async Task<IActionResult> GetMotd()
    {
        var settings = await _dataService.GetSettings();
        return Ok(new { message = settings.MessageOfTheDay ?? string.Empty });
    }
}
