using Microsoft.AspNetCore.Mvc;
using Zepwire.Server.Auth;
using Zepwire.Server.Services;
using Zepwire.Shared.Models;
using Zepwire.Shared.Services;

namespace Zepwire.Server.API;

[Route("api/custom-binaries")]
[ApiController]
public class CustomBinariesController(
    IDataService _dataService,
    IWebHostEnvironment _hostingEnvironment,
    IEmbeddedServerDataProvider _embeddedData) : ControllerBase
{
    [HttpGet("win-x86/desktop/{organizationId}")]
    public async Task<IActionResult> GetWinX86Desktop(string organizationId)
    {
        if (!Guid.TryParse(organizationId, out var parsedOrgGuid))
        {
            return BadRequest("Invalid organization identifier.");
        }
        var embeddedData = await GetEmbeddedData(parsedOrgGuid.ToString());
        var customPath = Path.Combine(_hostingEnvironment.ContentRootPath, "AppData", "Win-x86", "Zepwire_Desktop.exe");
        var contentPath = Path.Combine(_hostingEnvironment.WebRootPath, "Content", "Win-x86", "Zepwire_Desktop.exe");
        var filePath = System.IO.File.Exists(customPath) ? customPath : (System.IO.File.Exists(contentPath) ? contentPath : null);

        if (filePath == null)
        {
            return NotFound("Attended support client binary for Windows x86 was not found on server.");
        }

        var fileName = _embeddedData.GetEncodedFileName(filePath, embeddedData);
        var rs = System.IO.File.Open(filePath, FileMode.Open, FileAccess.Read, FileShare.Read);
        return File(rs, "application/octet-stream", fileName);
    }

    [HttpGet("win-x64/desktop/{organizationId}")]
    public async Task<IActionResult> GetWinX64Desktop(string organizationId)
    {
        if (!Guid.TryParse(organizationId, out var parsedOrgGuid))
        {
            return BadRequest("Invalid organization identifier.");
        }
        var embeddedData = await GetEmbeddedData(parsedOrgGuid.ToString());
        var customPath = Path.Combine(_hostingEnvironment.ContentRootPath, "AppData", "Win-x64", "Zepwire_Desktop.exe");
        var contentPath = Path.Combine(_hostingEnvironment.WebRootPath, "Content", "Win-x64", "Zepwire_Desktop.exe");
        var filePath = System.IO.File.Exists(customPath) ? customPath : (System.IO.File.Exists(contentPath) ? contentPath : null);

        if (filePath == null)
        {
            return NotFound("Attended support client binary for Windows x64 was not found on server.");
        }

        var fileName = _embeddedData.GetEncodedFileName(filePath, embeddedData);
        var rs = System.IO.File.Open(filePath, FileMode.Open, FileAccess.Read, FileShare.Read);
        return File(rs, "application/octet-stream", fileName);
    }

    [HttpPost("win-x86/desktop")]
    [ServiceFilter(typeof(ApiAuthorizationFilter))]
    [RequestSizeLimit(500_000_000)]
    public async Task<IActionResult> UploadWinX86Desktop([FromForm] IFormFile file)
    {
        if (User?.Identity?.IsAuthenticated != true)
        {
            return Unauthorized();
        }
        var user = await _dataService.GetUserByName(User.Identity.Name ?? "");
        if (!user.IsSuccess || user.Value == null || !user.Value.IsServerAdmin)
        {
            return Forbid();
        }
        if (file == null || file.Length == 0)
        {
            return BadRequest("No file was uploaded.");
        }

        using (var checkStream = file.OpenReadStream())
        {
            if (!FileUploadSecurity.ValidateInstallerSignature(checkStream, ".exe"))
            {
                return BadRequest("Uploaded file is not a valid Windows executable binary.");
            }
        }

        var dirPath = Path.Combine(_hostingEnvironment.ContentRootPath, "AppData", "Win-x86");
        Directory.CreateDirectory(dirPath);
        var filePath = Path.Combine(dirPath, "Zepwire_Desktop.exe");

        using var fs = System.IO.File.Open(filePath, FileMode.Create);
        await file.CopyToAsync(fs);
        return Ok();
    }

    [HttpPost("win-x64/desktop")]
    [ServiceFilter(typeof(ApiAuthorizationFilter))]
    [RequestSizeLimit(500_000_000)]
    public async Task<IActionResult> UploadWinX64Desktop([FromForm] IFormFile file)
    {
        if (User?.Identity?.IsAuthenticated != true)
        {
            return Unauthorized();
        }
        var user = await _dataService.GetUserByName(User.Identity.Name ?? "");
        if (!user.IsSuccess || user.Value == null || !user.Value.IsServerAdmin)
        {
            return Forbid();
        }
        if (file == null || file.Length == 0)
        {
            return BadRequest("No file was uploaded.");
        }

        using (var checkStream = file.OpenReadStream())
        {
            if (!FileUploadSecurity.ValidateInstallerSignature(checkStream, ".exe"))
            {
                return BadRequest("Uploaded file is not a valid Windows executable binary.");
            }
        }

        var dirPath = Path.Combine(_hostingEnvironment.ContentRootPath, "AppData", "Win-x64");
        Directory.CreateDirectory(dirPath);
        var filePath = Path.Combine(dirPath, "Zepwire_Desktop.exe");

        using var fs = System.IO.File.Open(filePath, FileMode.Create);
        await file.CopyToAsync(fs);
        return Ok();
    }

    private async Task<EmbeddedServerData> GetEmbeddedData(string? organizationId)
    {
        var defaultOrg = await _dataService.GetDefaultOrganization();

        if (defaultOrg.IsSuccess &&
            defaultOrg.Value.ID.Equals(organizationId, StringComparison.OrdinalIgnoreCase))
        {
            organizationId = null;
        }

        var settings = await _dataService.GetSettings();
        var serverUrl = !string.IsNullOrWhiteSpace(settings.ServerUrl)
            ? settings.ServerUrl.TrimEnd('/')
            : $"{(settings.ForceClientHttps ? "https" : Request.Scheme)}://{Request.Host}";
        return new EmbeddedServerData(new Uri(serverUrl), organizationId);
    }
}
