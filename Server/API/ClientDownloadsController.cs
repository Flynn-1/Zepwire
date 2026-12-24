using Microsoft.AspNetCore.Mvc;
using Zepwire.Server.Auth;
using Zepwire.Server.Data;
using Zepwire.Server.Extensions;
using Zepwire.Server.Services;
using Zepwire.Shared.Extensions;
using Zepwire.Shared.Models;
using Zepwire.Shared.Services;
using Zepwire.Shared.Utilities;
using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using System.Xml.Linq;
using FileIO = System.IO.File;

namespace Zepwire.Server.API;

[Route("api/[controller]")]
[ApiController]
public class ClientDownloadsController : ControllerBase
{
    private readonly IDataService _dataService;
    private readonly IEmbeddedServerDataProvider _embeddedDataSearcher;
    private static readonly SemaphoreSlim _macBrandLock = new(1, 1);
    private readonly SemaphoreSlim _fileLock = new(1, 1);
    private readonly IWebHostEnvironment _hostEnv;
    private readonly ILogger<ClientDownloadsController> _logger;
    private readonly IMsiPatcherService _msiPatcher;
    private readonly IAppDbFactory _appDbFactory;

    public ClientDownloadsController(
        IWebHostEnvironment hostEnv,
        IEmbeddedServerDataProvider embeddedDataSearcher,
        IDataService dataService,
        ILogger<ClientDownloadsController> logger,
        IMsiPatcherService msiPatcher,
        IAppDbFactory appDbFactory)
    {
        _hostEnv = hostEnv;
        _embeddedDataSearcher = embeddedDataSearcher;
        _dataService = dataService;
        _logger = logger;
        _msiPatcher = msiPatcher;
        _appDbFactory = appDbFactory;
    }

    // F-03: the Linux updater fetches its installer script + hash from these
    // routes and executes the script as root. Require an enrolled-device
    // token bound to the requested organization.
    private async Task<IActionResult?> AuthorizeDeviceTokenForOrgAsync(string organizationId)
    {
        using var db = _appDbFactory.GetContext();
        if (!await DeviceTokenValidation.IsValidDeviceTokenAsync(db, Request, organizationId))
        {
            _logger.LogWarning("Rejected unauthenticated installer-script request for org {OrgId} from {RemoteIp}.", organizationId, Request.HttpContext.Connection.RemoteIpAddress);
            return Unauthorized();
        }

        return null;
    }

    [HttpGet("version")]
    public IActionResult GetAgentVersion()
    {
        var version = AppVersionHelper.GetAppVersion("7.8.0");
        return Ok(new { version });
    }

    [HttpGet("desktop/{platformID}")]
    public async Task<IActionResult> GetDesktop(string platformID)
    {
        switch (platformID)
        {
            case "WindowsDesktop-x64":
                {
                    var filePath = Path.Combine("Content", "Win-x64", "Zepwire_Desktop.exe");
                    return await GetDesktopFile(filePath);
                }
            case "WindowsDesktop-x86":
                {
                    var filePath = Path.Combine("Content", "Win-x86", "Zepwire_Desktop.exe");
                    return await GetDesktopFile(filePath);
                }
            case "UbuntuDesktop":
                {
                    var filePath = Path.Combine("Content", "Linux-x64", "Zepwire_Desktop");
                    return await GetDesktopFile(filePath);
                }
            case "MacOS-x64":
                {
                    var filePath = Path.Combine("Content", "MacOS-x64", "Zepwire_Desktop.zip");
                    return await GetDesktopFile(filePath);
                }
            case "MacOS-arm64":
                {
                    var filePath = Path.Combine("Content", "MacOS-arm64", "Zepwire_Desktop.zip");
                    return await GetDesktopFile(filePath);
                }
            default:
                return NotFound();
        }
    }


    private static string BashSingleQuote(string value) => "'" + (value ?? string.Empty).Replace("'", "'\\''") + "'";
    private static string PowerShellSingleQuote(string value) => "'" + (value ?? string.Empty).Replace("'", "''") + "'";

    [HttpGet("desktop/{platformId}/{organizationId}")]
    public async Task<IActionResult> GetDesktop(string platformId, string organizationId)
    {
        if (!Guid.TryParse(organizationId, out var parsedOrgGuid))
        {
            return BadRequest("Invalid organization identifier.");
        }
        var orgId = parsedOrgGuid.ToString();
        switch (platformId)
        {
            case "WindowsDesktop-x64":
                {
                    var filePath = Path.Combine("Content", "Win-x64", "Zepwire_Desktop.exe");
                    return await GetDesktopFile(filePath, orgId);
                }
            case "WindowsDesktop-x86":
                {
                    var filePath = Path.Combine("Content", "Win-x86", "Zepwire_Desktop.exe");
                    return await GetDesktopFile(filePath, orgId);
                }
            case "UbuntuDesktop":
                {
                    var filePath = Path.Combine("Content", "Linux-x64", "Zepwire_Desktop");
                    return await GetDesktopFile(filePath, orgId);
                }
            case "MacOS-x64":
                {
                    var filePath = Path.Combine("Content", "MacOS-x64", "Zepwire_Desktop.zip");
                    return await GetDesktopFile(filePath, orgId);
                }
            case "MacOS-arm64":
                {
                    var filePath = Path.Combine("Content", "MacOS-arm64", "Zepwire_Desktop.zip");
                    return await GetDesktopFile(filePath, orgId);
                }
            default:
                return NotFound();
        }
    }

    [ServiceFilter(typeof(ApiAuthorizationFilter))]
    [RequiresPermission("downloads")]
    [HttpGet("{platformID}")]
    public async Task<IActionResult> GetInstaller(string platformID)
    {
        if (!Request.Headers.TryGetOrganizationId(out var orgId) || !Guid.TryParse(orgId, out var parsedOrgGuid))
        {
            return Unauthorized();
        }
        return await GetInstallFile(parsedOrgGuid.ToString(), platformID);
    }

    [HttpGet("{platformId}/{organizationId}")]
    public async Task<IActionResult> GetInstaller(string platformId, string organizationId)
    {
        var (errorResult, normalizedOrgId) = await ValidateOrganizationAsync(organizationId);
        if (errorResult != null)
        {
            return errorResult;
        }

        // F-03: script-based Linux installers are executed as root by the
        // agent updater — require an enrolled-device token for those
        // platforms. First-install/deployer flows for other platforms are
        // unchanged (they carry deployment credentials by design).
        if (platformId is "LinuxInstaller-x64" or "ManjaroInstaller-x64" or "UbuntuInstaller-x64")
        {
            if (await AuthorizeDeviceTokenForOrgAsync(normalizedOrgId!) is { } unauthorized)
            {
                return unauthorized;
            }
        }

        return await GetInstallFile(normalizedOrgId!, platformId);
    }

    [HttpGet("{platformId}/{organizationId}/sha256")]
    public async Task<IActionResult> GetInstallerSha256(string platformId, string organizationId)
    {
        var (errorResult, normalizedOrgId) = await ValidateOrganizationAsync(organizationId);
        if (errorResult != null)
        {
            return errorResult;
        }

        // F-03: this hash gates root script execution on Linux agents.
        if (await AuthorizeDeviceTokenForOrgAsync(normalizedOrgId!) is { } unauthorized)
        {
            return unauthorized;
        }

        if (!await _fileLock.WaitAsync(TimeSpan.FromSeconds(15)))
        {
            return StatusCode(StatusCodes.Status408RequestTimeout);
        }

        try
        {
            var scriptBytes = await BuildScriptInstallerBytesAsync(normalizedOrgId!, platformId);
            if (scriptBytes == null)
            {
                return NotFound();
            }

            return Content(ComputeSha256Hex(scriptBytes), "text/plain");
        }
        finally
        {
            _fileLock.Release();
        }
    }

    private async Task<(IActionResult? ErrorResult, string? NormalizedOrgId)> ValidateOrganizationAsync(string organizationId)
    {
        // 1. Strict format validation: organizationId must be a valid GUID
        if (string.IsNullOrWhiteSpace(organizationId) || !Guid.TryParse(organizationId, out var parsedOrgGuid))
        {
            _logger.LogWarning("Rejecting installer download: Invalid organizationId format '{OrgId}'.", organizationId);
            return (BadRequest("Invalid organization identifier format. A valid GUID is required."), null);
        }

        // 2. Database validation using accurate IDataService signature
        var orgResult = await _dataService.GetOrganizationById(parsedOrgGuid.ToString());
        if (!orgResult.IsSuccess || orgResult.Value == null)
        {
            return (NotFound("Organization not found."), null);
        }

        return (null, parsedOrgGuid.ToString());
    }

    [HttpGet("WindowsMsiInstaller/{organizationId}")]
    public async Task<IActionResult> GetWindowsMsiInstaller(string? organizationId)
    {
        if (string.IsNullOrWhiteSpace(organizationId) || !Guid.TryParse(organizationId, out var parsedOrgGuid))
        {
            return BadRequest("Invalid organization identifier format.");
        }
        organizationId = parsedOrgGuid.ToString();
        await LogRequest(nameof(GetWindowsMsiInstaller));
        var defaultOrg = await _dataService.GetDefaultOrganization();

        // Keep the real org ID — the agent needs it to register against the correct org.
        if (defaultOrg.IsSuccess &&
            defaultOrg.Value.ID.Equals(organizationId, StringComparison.OrdinalIgnoreCase))
        {
            organizationId = defaultOrg.Value.ID;
        }

        var serverUrl = await GetServerUrl();

        // Locate the base (unpatched) agent MSI on disk.
        var baseMsiPath = Path.Combine(_hostEnv.WebRootPath, "Content", "Zepwire_Agent.msi");
        if (!System.IO.File.Exists(baseMsiPath))
        {
            return Content("""
                <!DOCTYPE html>
                <html lang="en">
                <head>
                  <meta charset="UTF-8" />
                  <link rel="icon" type="image/png" href="/ZepwireIcon.png" />
                  <title>Zepwire - Download Error</title>
                  <style>
                    body { background:#0f172a; color:#f1f5f9; font-family:system-ui,sans-serif;
                           display:flex; align-items:center; justify-content:center; height:100vh; margin:0; }
                    .box { text-align:center; }
                    h1 { font-size:1.5rem; margin-bottom:.5rem; }
                    p { color:#94a3b8; }
                  </style>
                </head>
                <body>
                  <div class="box">
                    <h1>⚠️ Installer Not Found</h1>
                    <p>Base agent MSI not found on server. Please rebuild the installer.</p>
                  </div>
                </body>
                </html>
                """, "text/html");
        }


        try
        {
            // Patch a temporary copy of the MSI so HOSTURL and ORGID are baked
            // directly into the Property table.  The user can then simply double-click
            // the downloaded file — no command-line arguments required.
            var patchedBytes = await _msiPatcher.CreatePatchedMsiAsync(
                baseMsiPath, serverUrl, organizationId ?? string.Empty);

            return File(patchedBytes, "application/octet-stream", "Zepwire_Agent.msi");
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Could not patch agent MSI for download, falling back to base unpatched installer.");
            var fallbackBytes = await FileIO.ReadAllBytesAsync(baseMsiPath);
            return File(fallbackBytes, "application/octet-stream", "Zepwire_Agent.msi");
        }
    }

    [HttpGet("WindowsExeInstaller")]
    [HttpGet("WindowsExeInstaller/{organizationId?}")]
    public async Task<IActionResult> GetWindowsExeInstaller(string? organizationId = null)
    {
        await LogRequest(nameof(GetWindowsExeInstaller));
        var defaultOrg = await _dataService.GetDefaultOrganization();

        if (string.IsNullOrEmpty(organizationId) || organizationId.Equals("default", StringComparison.OrdinalIgnoreCase))
        {
            if (defaultOrg.IsSuccess)
            {
                organizationId = defaultOrg.Value.ID;
            }
        }
        else if (!Guid.TryParse(organizationId, out var parsedExeOrgGuid))
        {
            return BadRequest("Invalid organization identifier format.");
        }
        else if (defaultOrg.IsSuccess &&
            defaultOrg.Value.ID.Equals(parsedExeOrgGuid.ToString(), StringComparison.OrdinalIgnoreCase))
        {
            organizationId = defaultOrg.Value.ID;
        }
        else
        {
            organizationId = parsedExeOrgGuid.ToString();
        }

        var baseExePath = Path.Combine(_hostEnv.WebRootPath, "Content", "Zepwire_Agent.exe");
        if (!FileIO.Exists(baseExePath))
        {
            return Content("""
                <!DOCTYPE html>
                <html lang="en">
                <head>
                  <meta charset="UTF-8" />
                  <link rel="icon" type="image/png" href="/ZepwireIcon.png" />
                  <title>Zepwire - Download Error</title>
                  <style>
                    body { background:#0f172a; color:#f1f5f9; font-family:system-ui,sans-serif;
                           display:flex; align-items:center; justify-content:center; height:100vh; margin:0; }
                    .box { text-align:center; }
                    h1 { font-size:1.5rem; margin-bottom:.5rem; }
                    p { color:#94a3b8; }
                  </style>
                </head>
                <body>
                  <div class="box">
                    <h1>⚠️ Installer Not Found</h1>
                    <p>Base agent EXE not found on server. Please rebuild the installer.</p>
                  </div>
                </body>
                </html>
                """, "text/html");
        }

        var serverUrl = await GetServerUrl();
        var patchedBytes = await GetPatchedExeBytes(baseExePath, serverUrl, organizationId ?? string.Empty);
        return File(patchedBytes, "application/octet-stream", "Zepwire_Agent.exe");
    }

    [HttpGet("MacOSUninstaller")]
    [HttpGet("MacOSUninstall")]
    [HttpGet("MacOSUninstaller/{organizationId?}")]
    public async Task<IActionResult> GetMacOSUninstaller(string? organizationId = null)
    {
        await LogRequest(nameof(GetMacOSUninstaller));
        var filePath = Path.Combine(_hostEnv.WebRootPath, "Content", "uninstall-mac.sh");
        if (!FileIO.Exists(filePath))
        {
            return NotFound();
        }
        var fileBytes = await FileIO.ReadAllBytesAsync(filePath);
        return File(fileBytes, "application/x-sh", "uninstall-mac.sh");
    }

    [HttpGet("MacOSPppcProfile/{organizationId?}")]
    public async Task<IActionResult> GetMacOSPppcProfile(string? organizationId = null)
    {
        await LogRequest(nameof(GetMacOSPppcProfile));
        var profileXml = BuildMacOSPppcProfile();
        var fileBytes = Encoding.UTF8.GetBytes(profileXml);
        return File(fileBytes, "application/x-apple-aspen-config", "Zepwire-Permissions.mobileconfig");
    }

    private static string BuildMacOSPppcProfile()
    {
        return """
<?xml version="1.0" encoding="UTF-8"?>
<!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
<plist version="1.0">
<dict>
    <key>PayloadContent</key>
    <array>
        <dict>
            <key>PayloadDescription</key>
            <string>Grants Full Disk Access, Accessibility, and Screen Recording authorization for Zepwire Agent.</string>
            <key>PayloadDisplayName</key>
            <string>Zepwire Agent Privacy Preferences</string>
            <key>PayloadIdentifier</key>
            <string>com.zepwire.agent.pppc</string>
            <key>PayloadOrganization</key>
            <string>Zepwire</string>
            <key>PayloadType</key>
            <string>com.apple.TCC.configuration-profile-policy</string>
            <key>PayloadUUID</key>
            <string>7A3B2C1D-8E4F-4A5B-9C6D-1E2F3A4B5C6D</string>
            <key>PayloadVersion</key>
            <integer>1</integer>
            <key>Services</key>
            <dict>
                <key>SystemPolicyAllFiles</key>
                <array>
                    <dict>
                        <key>Allowed</key>
                        <true/>
                        <key>CodeRequirement</key>
                        <string>anchor apple generic and identifier "com.zepwire.agent"</string>
                        <key>Comment</key>
                        <string>Full Disk Access for Zepwire Agent</string>
                        <key>Identifier</key>
                        <string>com.zepwire.agent</string>
                        <key>IdentifierType</key>
                        <string>bundleID</string>
                        <key>StaticCode</key>
                        <true/>
                    </dict>
                    <dict>
                        <key>Allowed</key>
                        <true/>
                        <key>CodeRequirement</key>
                        <string>anchor apple generic and identifier "com.zepwire.agent"</string>
                        <key>Comment</key>
                        <string>Full Disk Access for Zepwire Agent executable</string>
                        <key>Identifier</key>
                        <string>/Applications/Zepwire Agent.app/Contents/MacOS/Zepwire_Agent</string>
                        <key>IdentifierType</key>
                        <string>path</string>
                        <key>StaticCode</key>
                        <true/>
                    </dict>
                </array>
                <key>Accessibility</key>
                <array>
                    <dict>
                        <key>Allowed</key>
                        <true/>
                        <key>CodeRequirement</key>
                        <string>anchor apple generic and identifier "com.zepwire.agent"</string>
                        <key>Comment</key>
                        <string>Accessibility control for Zepwire Agent</string>
                        <key>Identifier</key>
                        <string>com.zepwire.agent</string>
                        <key>IdentifierType</key>
                        <string>bundleID</string>
                        <key>StaticCode</key>
                        <true/>
                    </dict>
                </array>
                <key>ScreenCapture</key>
                <array>
                    <dict>
                        <key>Authorization</key>
                        <string>AllowStandardUserToSetSystemService</string>
                        <key>CodeRequirement</key>
                        <string>anchor apple generic and identifier "com.zepwire.agent"</string>
                        <key>Comment</key>
                        <string>Allow standard users to enable Screen Recording for Zepwire Agent</string>
                        <key>Identifier</key>
                        <string>com.zepwire.agent</string>
                        <key>IdentifierType</key>
                        <string>bundleID</string>
                        <key>StaticCode</key>
                        <true/>
                    </dict>
                </array>
            </dict>
        </dict>
    </array>
    <key>PayloadDescription</key>
    <string>Deploy via MDM (Jamf, Intune, Kandji, Mosyle) to pre-approve Full Disk Access and Accessibility for Zepwire Agent on supervised Macs.</string>
    <key>PayloadDisplayName</key>
    <string>Zepwire Agent Permissions (PPPC)</string>
    <key>PayloadIdentifier</key>
    <string>com.zepwire.agent.permissions</string>
    <key>PayloadOrganization</key>
    <string>Zepwire</string>
    <key>PayloadRemovalDisallowed</key>
    <false/>
    <key>PayloadScope</key>
    <string>System</string>
    <key>PayloadType</key>
    <string>Configuration</string>
    <key>PayloadUUID</key>
    <string>9E8D7C6B-5A4F-4E3D-2C1B-0A9F8E7D6C5B</string>
    <key>PayloadVersion</key>
    <integer>1</integer>
</dict>
</plist>
""";
    }

    private async Task<byte[]> GetPatchedExeBytes(string baseExePath, string serverUrl, string organizationId)
    {
        var fileBytes = await FileIO.ReadAllBytesAsync(baseExePath);
        var trailer = $"[ZEPWIRE_CONFIG:HOST={serverUrl};ORG={organizationId}]###ZEPWIRE_CONFIG_V1###";
        var trailerBytes = Encoding.UTF8.GetBytes(trailer);

        var resultBytes = new byte[fileBytes.Length + trailerBytes.Length];
        Buffer.BlockCopy(fileBytes, 0, resultBytes, 0, fileBytes.Length);
        Buffer.BlockCopy(trailerBytes, 0, resultBytes, fileBytes.Length, trailerBytes.Length);
        return resultBytes;
    }

    private static string ComputeSha256Hex(byte[] data) =>
        Convert.ToHexString(SHA256.HashData(data)).ToLowerInvariant();

    private async Task<byte[]?> BuildScriptInstallerBytesAsync(string organizationId, string platformID)
    {
        switch (platformID)
        {
            case "LinuxInstaller-x64":
            case "LinuxBin":
            case "LinuxAgent":
            case "ManjaroInstaller-x64":
            case "UbuntuInstaller-x64":
                {
                    var binPath = Path.Combine(_hostEnv.WebRootPath, "Content", "Zepwire_LinuxAgent_x64.bin");
                    if (FileIO.Exists(binPath))
                    {
                        return await BuildBinInstallerBytesAsync("Zepwire_LinuxAgent_x64.bin", organizationId);
                    }
                    var fileName = platformID.Contains("Manjaro") ? "Install-Manjaro-x64.sh" : "Install-Ubuntu-x64.sh";
                    return await BuildBashInstallerBytesAsync(fileName, organizationId);
                }
            case "MacOSInstaller-x64":
                return await BuildBashInstallerBytesAsync("Install-MacOS-x64.sh", organizationId);
            case "MacOSInstaller-arm64":
                return await BuildBashInstallerBytesAsync("Install-MacOS-arm64.sh", organizationId);
            default:
                return null;
        }
    }

    private async Task<byte[]?> BuildBashInstallerBytesAsync(string fileName, string organizationId)
    {
        var filePath = Path.Combine(_hostEnv.WebRootPath, "Content", fileName);
        if (!FileIO.Exists(filePath))
        {
            return null;
        }

        var fileContents = new List<string>();
        fileContents.AddRange(await FileIO.ReadAllLinesAsync(filePath));

        var hostIndex = fileContents.IndexOf("HostName=");
        var orgIndex = fileContents.IndexOf("Organization=");

        var serverUrl = await GetServerUrl();

        if (hostIndex >= 0) fileContents[hostIndex] = $"HostName={BashSingleQuote(serverUrl)}";
        if (orgIndex >= 0) fileContents[orgIndex] = $"Organization={BashSingleQuote(organizationId)}";
        return Encoding.UTF8.GetBytes(string.Join("\n", fileContents));
    }

    private async Task<IActionResult> GetBashInstaller(string fileName, string organizationId)
    {
        var fileBytes = await BuildBashInstallerBytesAsync(fileName, organizationId);
        if (fileBytes == null)
        {
            return NotFound();
        }

        Response.Headers["X-Script-Sha256"] = ComputeSha256Hex(fileBytes);
        return File(fileBytes, "application/octet-stream", fileName);
    }

    private async Task<byte[]?> BuildBinInstallerBytesAsync(string fileName, string organizationId)
    {
        var binPath = Path.Combine(_hostEnv.WebRootPath, "Content", fileName);
        if (!FileIO.Exists(binPath))
        {
            return null;
        }

        var allBytes = await FileIO.ReadAllBytesAsync(binPath);
        var serverUrl = await GetServerUrl();

        // Find \n::tar::$\r\n or \n::tar::$\n directly in raw bytes so binary payload is untouched
        var markerCrLf = Encoding.ASCII.GetBytes("\n::tar::$\r\n");
        var markerLf = Encoding.ASCII.GetBytes("\n::tar::$\n");

        static (int Index, int Length) FindMarker(byte[] bytes, byte[] crLf, byte[] lf)
        {
            var span = bytes.AsSpan();
            var idx = span.IndexOf(crLf);
            if (idx >= 0) return (idx, crLf.Length);
            idx = span.IndexOf(lf);
            return (idx, lf.Length);
        }

        var (markerIndex, markerLength) = FindMarker(allBytes, markerCrLf, markerLf);

        if (markerIndex < 0)
        {
            return allBytes;
        }

        var headerText = Encoding.UTF8.GetString(allBytes, 0, markerIndex)
            .TrimStart('\uFEFF')
            .Replace("\r\n", "\n")
            .Replace("\r", "\n");

        headerText = headerText.Replace("HostName=\"\"", $"HostName={BashSingleQuote(serverUrl)}");
        headerText = headerText.Replace("Organization=\"\"", $"Organization={BashSingleQuote(organizationId)}");

        var modifiedHeaderBytes = Encoding.UTF8.GetBytes(headerText + "\n::tar::$\n");
        var payloadStart = markerIndex + markerLength;
        var payloadByteLength = allBytes.Length - payloadStart;

        if (payloadByteLength <= 0)
        {
            return allBytes;
        }

        var resultBytes = new byte[modifiedHeaderBytes.Length + payloadByteLength];
        Buffer.BlockCopy(modifiedHeaderBytes, 0, resultBytes, 0, modifiedHeaderBytes.Length);
        Buffer.BlockCopy(allBytes, payloadStart, resultBytes, modifiedHeaderBytes.Length, payloadByteLength);

        return resultBytes;
    }

    private async Task<IActionResult> GetBinInstaller(string fileName, string organizationId)
    {
        var resultBytes = await BuildBinInstallerBytesAsync(fileName, organizationId);
        if (resultBytes == null)
        {
            return NotFound();
        }

        Response.Headers["X-Script-Sha256"] = ComputeSha256Hex(resultBytes);
        return File(resultBytes, "application/octet-stream", fileName);
    }

    private async Task<IActionResult> GetDesktopFile(string relativeFilePath, string? organizationId = null)
    {
        await LogRequest(nameof(GetDesktopFile));
        var defaultOrg = await _dataService.GetDefaultOrganization();

        // The default org will be used if unspecified, so might as well save the
        // space in the file name.
        if (defaultOrg.IsSuccess && 
            defaultOrg.Value.ID.Equals(organizationId, StringComparison.OrdinalIgnoreCase))
        {
            organizationId = null;
        }

        var serverUrl = await GetServerUrl();

        var embeddedData = new EmbeddedServerData(new Uri(serverUrl), organizationId);
        var fileName = _embeddedDataSearcher.GetEncodedFileName(relativeFilePath, embeddedData);
        return File(relativeFilePath, "application/octet-stream", fileName);
    }

    private async Task<IActionResult> GetInstallFile(string organizationId, string platformID)
    {
        var settings = await _dataService.GetSettings();
        await LogRequest(nameof(GetInstallFile));

        if (!await _fileLock.WaitAsync(TimeSpan.FromSeconds(15)))
        {
            return StatusCode(StatusCodes.Status408RequestTimeout);
        }

        try
        {
            switch (platformID)
            {
                case "WindowsExeInstaller":
                case "WindowsExe":
                    {
                        var baseExePath = Path.Combine(_hostEnv.WebRootPath, "Content", "Zepwire_Agent.exe");
                        if (!FileIO.Exists(baseExePath))
                        {
                            return NotFound();
                        }
                        var serverUrl = await GetServerUrl();
                        var patchedBytes = await GetPatchedExeBytes(baseExePath, serverUrl, organizationId ?? string.Empty);
                        return File(patchedBytes, "application/octet-stream", "Zepwire_Agent.exe");
                    }
                case "WindowsInstaller":
                    {
                        var serverUrl = await GetServerUrl();

                        var filePath = Path.Combine(_hostEnv.WebRootPath, "Content", "Install-Zepwire.ps1");
                        if (!FileIO.Exists(filePath))
                        {
                            return NotFound();
                        }
                        
                        var fileContents = await FileIO.ReadAllLinesAsync(filePath);
                        var hostIndex = fileContents.IndexWhere(x => 
                            x.Contains("[string]$HostName = $null", StringComparison.OrdinalIgnoreCase));
                        var orgIndex = fileContents.IndexWhere(x => 
                            x.Contains("[string]$Organization = $null", StringComparison.OrdinalIgnoreCase));

                        if (hostIndex < 0 || orgIndex < 0)
                        {
                            return NotFound();
                        }

                        fileContents[hostIndex] = $"[string]$HostName = {PowerShellSingleQuote(serverUrl)}";
                        fileContents[orgIndex] = $"[string]$Organization = {PowerShellSingleQuote(organizationId)}";
                        var fileBytes = Encoding.UTF8.GetBytes(string.Join("\n", fileContents));

                        return File(fileBytes, "application/octet-stream", "Install-Zepwire.ps1");
                    }
                case "LinuxInstaller-x64":
                case "LinuxBin":
                case "LinuxAgent":
                case "ManjaroInstaller-x64":
                case "UbuntuInstaller-x64":
                    {
                        var binPath = Path.Combine(_hostEnv.WebRootPath, "Content", "Zepwire_LinuxAgent_x64.bin");
                        if (FileIO.Exists(binPath))
                        {
                            return await GetBinInstaller("Zepwire_LinuxAgent_x64.bin", organizationId);
                        }
                        var fileName = platformID.Contains("Manjaro") ? "Install-Manjaro-x64.sh" : "Install-Ubuntu-x64.sh";
                        return await GetBashInstaller(fileName, organizationId);
                    }
                case "MacOSInstaller-x64":
                    {
                        var fileName = "Install-MacOS-x64.sh";

                        return await GetBashInstaller(fileName, organizationId);
                    }
                case "MacOSInstaller-arm64":
                    {
                        var fileName = "Install-MacOS-arm64.sh";

                        return await GetBashInstaller(fileName, organizationId);
                    }
                case "MacOSPkg-universal":
                    {
                        var filePath = Path.Combine(_hostEnv.WebRootPath, "Content", "Zepwire-7.8.0-macOS-Universal.pkg");
                        if (FileIO.Exists(filePath))
                        {
                            var serverUrl = await GetServerUrl();
                            var embeddedData = new EmbeddedServerData(new Uri(serverUrl), organizationId);
                            var fileName = _embeddedDataSearcher.GetEncodedFileName(filePath, embeddedData);
                            var brandedPath = await GetBrandedMacPkgPathAsync(filePath, organizationId);
                            return PhysicalFile(brandedPath, "application/octet-stream", fileName);
                        }
                        return NotFound();
                    }
                case "MacOSPkg-arm64":
                    {
                        var filePath = Path.Combine(_hostEnv.WebRootPath, "Content", "Zepwire-7.8.0-macOS-arm64.pkg");
                        if (FileIO.Exists(filePath))
                        {
                            var serverUrl = await GetServerUrl();
                            var embeddedData = new EmbeddedServerData(new Uri(serverUrl), organizationId);
                            var fileName = _embeddedDataSearcher.GetEncodedFileName(filePath, embeddedData);
                            var brandedPath = await GetBrandedMacPkgPathAsync(filePath, organizationId);
                            return PhysicalFile(brandedPath, "application/octet-stream", fileName);
                        }
                        return NotFound();
                    }
                case "MacOSDmg-arm64":
                    {
                        var filePath = Path.Combine(_hostEnv.WebRootPath, "Content", "Zepwire-7.8.0-macOS-arm64.dmg");
                        if (FileIO.Exists(filePath))
                        {
                            var serverUrl = await GetServerUrl();
                            var embeddedData = new EmbeddedServerData(new Uri(serverUrl), organizationId);
                            var fileName = _embeddedDataSearcher.GetEncodedFileName(filePath, embeddedData);
                            return PhysicalFile(filePath, "application/octet-stream", fileName);
                        }
                        return NotFound();
                    }
                case "MacOSPkg-x64":
                    {
                        var filePath = Path.Combine(_hostEnv.WebRootPath, "Content", "Zepwire-7.8.0-macOS-x64.pkg");
                        if (FileIO.Exists(filePath))
                        {
                            var serverUrl = await GetServerUrl();
                            var embeddedData = new EmbeddedServerData(new Uri(serverUrl), organizationId);
                            var fileName = _embeddedDataSearcher.GetEncodedFileName(filePath, embeddedData);
                            var brandedPath = await GetBrandedMacPkgPathAsync(filePath, organizationId);
                            return PhysicalFile(brandedPath, "application/octet-stream", fileName);
                        }
                        return NotFound();
                    }
                case "MacOSDmg-x64":
                    {
                        var filePath = Path.Combine(_hostEnv.WebRootPath, "Content", "Zepwire-7.8.0-macOS-x64.dmg");
                        if (FileIO.Exists(filePath))
                        {
                            var serverUrl = await GetServerUrl();
                            var embeddedData = new EmbeddedServerData(new Uri(serverUrl), organizationId);
                            var fileName = _embeddedDataSearcher.GetEncodedFileName(filePath, embeddedData);
                            return PhysicalFile(filePath, "application/octet-stream", fileName);
                        }
                        return NotFound();
                    }
                case "MacOSUninstaller":
                case "MacOSUninstall":
                    {
                        var filePath = Path.Combine(_hostEnv.WebRootPath, "Content", "uninstall-mac.sh");
                        if (FileIO.Exists(filePath))
                        {
                            var fileBytes = await FileIO.ReadAllBytesAsync(filePath);
                            return File(fileBytes, "application/x-sh", "uninstall-mac.sh");
                        }
                        return NotFound();
                    }
                case "MacOSPppcProfile":
                    {
                        var fileBytes = Encoding.UTF8.GetBytes(BuildMacOSPppcProfile());
                        return File(fileBytes, "application/x-apple-aspen-config", "Zepwire-Permissions.mobileconfig");
                    }
                default:
                    return BadRequest();
            }
        }
        finally
        {
            _fileLock.Release();
        }
    }

    private async Task LogRequest(string methodName)
    {
        var settings = await _dataService.GetSettings();
        if (settings.UseHttpLogging)
        {
            var ip = Request.HttpContext.Connection.RemoteIpAddress;
            if (ip?.IsIPv4MappedToIPv6 == true)
            {
                ip = ip.MapToIPv4();
            }

            var effectiveScheme = settings.ForceClientHttps ? "https" : Request.Scheme;

            _logger.LogInformation(
                "Started client download via {methodName}.  Effective Scheme: {scheme}.  Effective Host: {host}.  Remote IP: {ip}.",
                methodName,
                effectiveScheme,
                Request.Host,
                $"{ip}");
        }
    }

    private async Task<string> GetServerUrl()
    {
        var settings = await _dataService.GetSettings();
        if (!string.IsNullOrWhiteSpace(settings.ServerUrl) &&
            Uri.TryCreate(settings.ServerUrl.Trim(), UriKind.Absolute, out var configuredUri) &&
            (configuredUri.Scheme == Uri.UriSchemeHttp || configuredUri.Scheme == Uri.UriSchemeHttps))
        {
            // F-02: an explicitly configured http:// ServerUrl is honoured only
            // for loopback (dev); remote agents must never be pointed at plaintext.
            if (configuredUri.Scheme == Uri.UriSchemeHttp && !configuredUri.IsLoopback)
            {
                _logger.LogWarning(
                    "Configured ServerUrl uses plaintext HTTP for a non-loopback host ({Host}); upgrading installer URLs to HTTPS (F-02).",
                    configuredUri.Host);
                return $"https://{configuredUri.Authority}";
            }

            return configuredUri.GetLeftPart(UriPartial.Authority).TrimEnd('/');
        }

        // F-02: installer URLs default to HTTPS. Request.Scheme is honoured only
        // for loopback Host headers (local dev behind a terminal proxy).
        var effectiveScheme = settings.ForceClientHttps ? "https" : Request.Scheme;
        var host = Request.Host.Value;
        if (string.IsNullOrWhiteSpace(host))
        {
            throw new InvalidOperationException("Invalid server host header.");
        }

        if (effectiveScheme == Uri.UriSchemeHttp && !IsLoopbackHost(Request.Host.Host))
        {
            _logger.LogWarning(
                "Client download requested over HTTP from non-loopback host {Host} with ForceClientHttps disabled; issuing HTTPS installer URL (F-02).",
                Request.Host.Value);
            effectiveScheme = "https";
        }

        if (host.Contains(":3000"))
        {
            host = host.Replace(":3000", ":5000");
        }

        var candidate = $"{effectiveScheme}://{host}";
        if (!Uri.TryCreate(candidate, UriKind.Absolute, out var validatedUri) ||
            (validatedUri.Scheme != Uri.UriSchemeHttp && validatedUri.Scheme != Uri.UriSchemeHttps) ||
            candidate.IndexOfAny(new[] { '"', '\'', '$', '`', ';', '\r', '\n', ' ', '\t', '&', '|', '<', '>' }) >= 0)
        {
            throw new InvalidOperationException("Invalid server host header.");
        }

        return validatedUri.GetLeftPart(UriPartial.Authority).TrimEnd('/');
    }

    private static bool IsLoopbackHost(string? host)
    {
        if (string.IsNullOrWhiteSpace(host))
        {
            return false;
        }

        if (host.Equals("localhost", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        return System.Net.IPAddress.TryParse(host, out var ip) && System.Net.IPAddress.IsLoopback(ip);
    }

    private async Task<string> GetBrandedMacPkgPathAsync(string basePkgPath, string organizationId)
    {
        if (!OperatingSystem.IsMacOS() || string.IsNullOrWhiteSpace(organizationId))
        {
            return basePkgPath;
        }

        try
        {
            var brandingResult = await _dataService.GetBrandingInfo(organizationId);
            if (!brandingResult.IsSuccess || brandingResult.Value is null)
            {
                return basePkgPath;
            }

            var product = (brandingResult.Value.Product ?? string.Empty).Trim();
            var iconBytes = brandingResult.Value.Icon;
            var hasCustomProduct = !string.IsNullOrWhiteSpace(product) && !product.Equals("Zepwire", StringComparison.OrdinalIgnoreCase);
            var hasCustomIcon = iconBytes is { Length: > 0 };

            if (!hasCustomProduct && !hasCustomIcon)
            {
                return basePkgPath;
            }

            var baseTicks = FileIO.GetLastWriteTimeUtc(basePkgPath).Ticks;
            var hashInput = new List<byte>();
            hashInput.AddRange(BitConverter.GetBytes(baseTicks));
            hashInput.AddRange(Encoding.UTF8.GetBytes(product));
            if (hasCustomIcon)
            {
                hashInput.AddRange(iconBytes!);
            }
            var hashHex = Convert.ToHexString(SHA256.HashData(hashInput.ToArray())).ToLowerInvariant()[..16];
            var safeOrg = new string(organizationId.Where(c => char.IsLetterOrDigit(c) || c == '-' || c == '_').ToArray());
            var cacheDir = Path.Combine(Path.GetTempPath(), "zepwire_branded_pkgs");
            Directory.CreateDirectory(cacheDir);
            var cachedPkgPath = Path.Combine(cacheDir, $"{safeOrg}_{hashHex}_{Path.GetFileName(basePkgPath)}");

            if (FileIO.Exists(cachedPkgPath))
            {
                return cachedPkgPath;
            }

            await _macBrandLock.WaitAsync();
            try
            {
                if (FileIO.Exists(cachedPkgPath))
                {
                    return cachedPkgPath;
                }

                var workDir = Path.Combine(cacheDir, $"work_{Guid.NewGuid():N}");
                Directory.CreateDirectory(workDir);
                try
                {
                    var expandedDir = Path.Combine(workDir, "expanded");
                    if (!await RunToolAsync("/usr/sbin/pkgutil", ["--expand-full", basePkgPath, expandedDir]))
                    {
                        return basePkgPath;
                    }

                    var pkgInfoPath = Path.Combine(expandedDir, "component.pkg", "PackageInfo");
                    var pkgIdentifier = "com.zepwire.agent.universal";
                    var pkgVersion = AppVersionHelper.GetAppVersion("7.8.0");
                    if (FileIO.Exists(pkgInfoPath))
                    {
                        var doc = XDocument.Load(pkgInfoPath);
                        pkgIdentifier = doc.Root?.Attribute("identifier")?.Value ?? pkgIdentifier;
                        pkgVersion = doc.Root?.Attribute("version")?.Value ?? pkgVersion;
                    }

                    var payloadDir = Path.Combine(expandedDir, "component.pkg", "Payload");
                    var scriptsDir = Path.Combine(expandedDir, "component.pkg", "Scripts");
                    var distPath = Path.Combine(expandedDir, "Distribution");

                    var appBundles = new (string RelativePath, string DisplayName)[]
                    {
                        (Path.Combine("Applications", "Zepwire Agent.app"), hasCustomProduct ? $"{product} Agent" : "Zepwire Agent"),
                        (Path.Combine("Library", "Application Support", "Zepwire", "Tray", "Zepwire Tray.app"), hasCustomProduct ? $"{product} Tray" : "Zepwire Tray"),
                        (Path.Combine("Applications", "Uninstall Zepwire.app"), hasCustomProduct ? $"Uninstall {product}" : "Uninstall Zepwire"),
                    };

                    string? icnsPath = null;
                    if (hasCustomIcon)
                    {
                        icnsPath = await BuildSquircleIcnsAsync(iconBytes!, workDir);
                    }

                    foreach (var (relPath, displayName) in appBundles)
                    {
                        var bundlePath = Path.Combine(payloadDir, relPath);
                        if (!Directory.Exists(bundlePath))
                        {
                            continue;
                        }

                        if (!string.IsNullOrEmpty(icnsPath) && FileIO.Exists(icnsPath))
                        {
                            var resDir = Path.Combine(bundlePath, "Contents", "Resources");
                            Directory.CreateDirectory(resDir);
                            FileIO.Copy(icnsPath, Path.Combine(resDir, "AppIcon.icns"), overwrite: true);
                        }

                        if (hasCustomProduct)
                        {
                            var plistPath = Path.Combine(bundlePath, "Contents", "Info.plist");
                            if (FileIO.Exists(plistPath))
                            {
                                await RunToolAsync("/usr/libexec/PlistBuddy", ["-c", $"Set :CFBundleDisplayName {displayName}", plistPath]);
                                await RunToolAsync("/usr/libexec/PlistBuddy", ["-c", $"Set :CFBundleName {displayName}", plistPath]);
                            }
                        }

                        await RunToolAsync("/usr/bin/codesign", ["--force", "--deep", "--sign", "-", bundlePath]);
                    }

                    var rebuiltComponentPath = Path.Combine(workDir, "component.pkg");
                    var pkgBuildArgs = new List<string>
                    {
                        "--root", payloadDir,
                        "--identifier", pkgIdentifier,
                        "--version", pkgVersion,
                        "--compression", "latest",
                        "--install-location", "/"
                    };
                    if (Directory.Exists(scriptsDir))
                    {
                        pkgBuildArgs.Add("--scripts");
                        pkgBuildArgs.Add(scriptsDir);
                    }
                    pkgBuildArgs.Add(rebuiltComponentPath);

                    if (!await RunToolAsync("/usr/bin/pkgbuild", pkgBuildArgs))
                    {
                        return basePkgPath;
                    }

                    var tmpOutPkg = Path.Combine(workDir, "branded.pkg");
                    var productBuildArgs = FileIO.Exists(distPath)
                        ? new[] { "--distribution", distPath, "--package-path", workDir, tmpOutPkg }
                        : new[] { "--package", rebuiltComponentPath, tmpOutPkg };

                    if (!await RunToolAsync("/usr/bin/productbuild", productBuildArgs) || !FileIO.Exists(tmpOutPkg))
                    {
                        return basePkgPath;
                    }

                    FileIO.Move(tmpOutPkg, cachedPkgPath, overwrite: true);
                    _logger.LogInformation("Built branded macOS installer for org {OrgId}: {Path}", organizationId, cachedPkgPath);
                    return cachedPkgPath;
                }
                finally
                {
                    try { Directory.Delete(workDir, recursive: true); } catch { }
                }
            }
            finally
            {
                _macBrandLock.Release();
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to build branded macOS installer for org {OrgId}; serving base package.", organizationId);
            return basePkgPath;
        }
    }

    private async Task<string?> BuildSquircleIcnsAsync(byte[] iconBytes, string workDir)
    {
        var rawPng = Path.Combine(workDir, "raw.png");
        var squirclePng = Path.Combine(workDir, "squircle.png");
        var iconsetDir = Path.Combine(workDir, "AppIcon.iconset");
        var icnsOut = Path.Combine(workDir, "AppIcon.icns");

        await FileIO.WriteAllBytesAsync(rawPng, iconBytes);

        var jxaScript =
            "ObjC.import('AppKit');" +
            $"var src = $.NSImage.alloc.initWithContentsOfFile('{rawPng}');" +
            "if (src) {" +
            "  var size = 1024;" +
            "  var rep = $.NSBitmapImageRep.alloc.initWithBitmapDataPlanesPixelsWidePixelsHighBitsPerSampleSamplesPerPixelHasAlphaIsPlanarColorSpaceNameBytesPerRowBitsPerPixel(null, size, size, 8, 4, true, false, $.NSCalibratedRGBColorSpace, 0, 0);" +
            "  var ctx = $.NSGraphicsContext.graphicsContextWithBitmapImageRep(rep);" +
            "  $.NSGraphicsContext.saveGraphicsState;" +
            "  $.NSGraphicsContext.setCurrentContext(ctx);" +
            "  var rect = $.NSMakeRect(100, 100, 824, 824);" +
            "  var path = $.NSBezierPath.bezierPathWithRoundedRectXRadiusYRadius(rect, 185, 185);" +
            "  var topColor = $.NSColor.colorWithSRGBRedGreenBlueAlpha(0.92, 0.92, 0.93, 1.0);" +
            "  var botColor = $.NSColor.colorWithSRGBRedGreenBlueAlpha(0.76, 0.77, 0.79, 1.0);" +
            "  var grad = $.NSGradient.alloc.initWithStartingColorEndingColor(botColor, topColor);" +
            "  grad.drawInBezierPathAngle(path, 90);" +
            "  var srcSize = src.size;" +
            "  var maxInner = 580;" +
            "  var scale = Math.min(maxInner / srcSize.width, maxInner / srcSize.height);" +
            "  var dw = srcSize.width * scale;" +
            "  var dh = srcSize.height * scale;" +
            "  var dx = (size - dw) / 2;" +
            "  var dy = (size - dh) / 2;" +
            "  src.drawInRectFromRectOperationFraction($.NSMakeRect(dx, dy, dw, dh), $.NSZeroRect, $.NSCompositingOperationSourceOver, 1.0);" +
            "  ctx.flushGraphics;" +
            "  $.NSGraphicsContext.restoreGraphicsState;" +
            $"  var pngData = rep.representationUsingTypeProperties($.NSBitmapImageFileTypePNG, $({{}}));" +
            $"  if (pngData) {{ pngData.writeToFileAtomically('{squirclePng}', true); }}" +
            "}";

        if (!await RunToolAsync("/usr/bin/osascript", ["-l", "JavaScript", "-e", jxaScript]) || !FileIO.Exists(squirclePng))
        {
            return null;
        }

        Directory.CreateDirectory(iconsetDir);
        var sizes = new[] { 16, 32, 128, 256, 512 };
        foreach (var s in sizes)
        {
            await RunToolAsync("/usr/bin/sips", ["-z", s.ToString(), s.ToString(), squirclePng, "--out", Path.Combine(iconsetDir, $"icon_{s}x{s}.png")]);
            var s2 = s * 2;
            await RunToolAsync("/usr/bin/sips", ["-z", s2.ToString(), s2.ToString(), squirclePng, "--out", Path.Combine(iconsetDir, $"icon_{s}x{s}@2x.png")]);
        }

        return await RunToolAsync("/usr/bin/iconutil", ["-c", "icns", iconsetDir, "-o", icnsOut]) && FileIO.Exists(icnsOut)
            ? icnsOut
            : null;
    }

    private async Task<bool> RunToolAsync(string fileName, IEnumerable<string> args)
    {
        try
        {
            var psi = new ProcessStartInfo
            {
                FileName = fileName,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true
            };
            foreach (var arg in args)
            {
                psi.ArgumentList.Add(arg);
            }

            using var proc = Process.Start(psi);
            if (proc is null)
            {
                return false;
            }

            var stderrTask = proc.StandardError.ReadToEndAsync();
            await proc.WaitForExitAsync();
            if (proc.ExitCode != 0)
            {
                var stderr = await stderrTask;
                _logger.LogWarning("Command {Tool} exited with {Code}: {Stderr}", fileName, proc.ExitCode, stderr);
                return false;
            }

            return true;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to run {Tool}.", fileName);
            return false;
        }
    }
}
