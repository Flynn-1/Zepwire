using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.AspNetCore.SignalR;
using Zepwire.Server.Auth;
using Zepwire.Server.Data;
using Zepwire.Server.Hubs;
using RatePolicyNames = Zepwire.Server.RateLimiting.PolicyNames;
using Zepwire.Server.RateLimiting;
using Zepwire.Server.Services;
using Zepwire.Shared.Interfaces;
using System.Net;
using System.Security.Cryptography;

namespace Zepwire.Server.API;

[Route("api/[controller]")]
[ApiController]
public class AgentUpdateController : ControllerBase
{
    private readonly IHubContext<AgentHub, IAgentHubClient> _agentHubContext;
    private readonly ILogger<AgentUpdateController> _logger;
    private readonly IDataService _dataService;
    private readonly IWebHostEnvironment _hostEnv;
    private readonly IAgentHubSessionCache _serviceSessionCache;
    private readonly IAppDbFactory _appDbFactory;

    public AgentUpdateController(IWebHostEnvironment hostingEnv,
        IDataService dataService,
        IAgentHubSessionCache serviceSessionCache,
        IHubContext<AgentHub, IAgentHubClient> agentHubContext,
        IAppDbFactory appDbFactory,
        ILogger<AgentUpdateController> logger)
    {
        _hostEnv = hostingEnv;
        _dataService = dataService;
        _serviceSessionCache = serviceSessionCache;
        _agentHubContext = agentHubContext;
        _appDbFactory = appDbFactory;
        _logger = logger;
    }

    // F-03: update packages and their hashes are same-channel data; without
    // authentication anyone could fetch (or, via a MITM, replace) both. Require
    // a valid enrolled-device verification token in the
    // X-Device-Verification-Token header.
    private async Task<ActionResult?> AuthorizeDeviceTokenAsync()
    {
        using var db = _appDbFactory.GetContext();
        if (!await DeviceTokenValidation.IsValidDeviceTokenAsync(db, Request))
        {
            _logger.LogWarning("Rejected unauthenticated agent update download from {RemoteIp}.", Request.HttpContext.Connection.RemoteIpAddress);
            return Unauthorized();
        }

        return null;
    }

    [HttpGet("[action]/{platform}")]
    [EnableRateLimiting(RatePolicyNames.AgentUpdateDownloads)]
    public async Task<ActionResult> DownloadPackage(string platform, [FromQuery] string? deviceId = null)
    {
        if (await AuthorizeDeviceTokenAsync() is { } unauthorized)
        {
            return unauthorized;
        }

        try
        {
            if (!string.IsNullOrWhiteSpace(deviceId) && await CheckForDeviceBanById(deviceId))
            {
                return BadRequest();
            }

            if (!TryResolvePackagePath(platform, out var filePath) || !System.IO.File.Exists(filePath))
            {
                var remoteIp = $"{Request?.HttpContext?.Connection?.RemoteIpAddress}";
                _logger.LogWarning(
                    "Unknown or missing platform package requested in {className}. Platform: {platform}. IP: {remoteIp}.",
                    nameof(AgentUpdateController),
                    platform,
                    remoteIp);
                return BadRequest();
            }

            var sha256 = await ComputeOrReadSha256Async(filePath);
            Response.Headers["X-Package-Sha256"] = sha256;

            var fileStream = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            return File(fileStream, "application/octet-stream", "ZepwireUpdate.zip");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error while downloading package.");
            return StatusCode((int)HttpStatusCode.InternalServerError);
        }
    }

    [HttpGet("[action]/{platform}/sha256")]
    [EnableRateLimiting(RatePolicyNames.AgentUpdateDownloads)]
    public async Task<ActionResult> DownloadPackageSha256(string platform)
    {
        if (await AuthorizeDeviceTokenAsync() is { } unauthorized)
        {
            return unauthorized;
        }

        if (!TryResolvePackagePath(platform, out var filePath) || !System.IO.File.Exists(filePath))
        {
            return NotFound();
        }
        var sha256 = await ComputeOrReadSha256Async(filePath);
        return Content(sha256, "text/plain");
    }

    private bool TryResolvePackagePath(string platform, out string filePath)
    {
        filePath = platform.ToLowerInvariant() switch
        {
            "win-x64" => Path.Combine(_hostEnv.WebRootPath, "Content", "Zepwire-Win-x64.zip"),
            "win-x86" => Path.Combine(_hostEnv.WebRootPath, "Content", "Zepwire-Win-x86.zip"),
            "linux" => Path.Combine(_hostEnv.WebRootPath, "Content", "Zepwire-Linux.zip"),
            "macos-x64" => Path.Combine(_hostEnv.WebRootPath, "Content", "Zepwire-MacOS-x64.zip"),
            "macos-arm64" or "macos" => Path.Combine(_hostEnv.WebRootPath, "Content", "Zepwire-MacOS-arm64.zip"),
            _ => string.Empty
        };
        return !string.IsNullOrEmpty(filePath);
    }

    private static async Task<string> ComputeOrReadSha256Async(string filePath)
    {
        var sidecar = filePath + ".sha256";
        if (System.IO.File.Exists(sidecar))
        {
            var sidecarContent = (await System.IO.File.ReadAllTextAsync(sidecar)).Trim();
            if (!string.IsNullOrWhiteSpace(sidecarContent))
            {
                return sidecarContent.Split(' ', StringSplitOptions.RemoveEmptyEntries)[0].ToLowerInvariant();
            }
        }
        await using var fs = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        var hash = await SHA256.HashDataAsync(fs);
        return Convert.ToHexString(hash).ToLowerInvariant();
    }


    [HttpGet("[action]/{platform}/{downloadId}")]
    [ActionName("DownloadPackage")]
    [EnableRateLimiting(RatePolicyNames.AgentUpdateDownloads)]
    [Obsolete("This method is only for backwards compatibility.  Remove after a few releases.")]
    public async Task<ActionResult> DownloadPackageLegacy(string platform, string downloadId)
    {
        return await DownloadPackage(platform);
    }

    private async Task<bool> CheckForDeviceBanById(string deviceId)
    {
        if (string.IsNullOrWhiteSpace(deviceId))
        {
            return false;
        }

        var settings = await _dataService.GetSettings();
        if (settings.BannedDevices.Any(x => x.Equals(deviceId, StringComparison.OrdinalIgnoreCase)))
        {
            _logger.LogInformation("Device ID ({deviceId}) is banned. Sending uninstall command.", deviceId);
            if (_serviceSessionCache.TryGetConnectionId(deviceId, out var connId))
            {
                await _agentHubContext.Clients.Client(connId).UninstallAgent();
            }
            return true;
        }

        return false;
    }
}

