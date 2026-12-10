using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.Caching.Distributed;
using Zepwire.Server.Auth;
using Zepwire.Server.Extensions;
using Zepwire.Server.Hubs;
using Zepwire.Server.Services;
using Zepwire.Shared;
using Zepwire.Shared.Interfaces;
using Zepwire.Shared.Utilities;
using RatePolicyNames = Zepwire.Server.RateLimiting.PolicyNames;
using System;
using System.IO;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;

namespace Zepwire.Server.API;

[Route("api/[controller]")]
[ApiController]
[ServiceFilter(typeof(ApiAuthorizationFilter))]
[ValidateDeviceAccess("deviceId")]
public class FileManagerController : ControllerBase
{
    private readonly IHubContext<AgentHub, IAgentHubClient> _agentHubContext;
    private readonly IAgentHubSessionCache _sessionCache;
    private readonly IDataService _dataService;
    private readonly IExpiringTokenService _expiringTokenService;
    private readonly IDistributedCache _distributedCache;
    private readonly ILogger<FileManagerController> _logger;

    public FileManagerController(
        IHubContext<AgentHub, IAgentHubClient> agentHubContext,
        IAgentHubSessionCache sessionCache,
        IDataService dataService,
        IExpiringTokenService expiringTokenService,
        IDistributedCache distributedCache,
        ILogger<FileManagerController> logger)
    {
        _agentHubContext = agentHubContext;
        _sessionCache = sessionCache;
        _dataService = dataService;
        _expiringTokenService = expiringTokenService;
        _distributedCache = distributedCache;
        _logger = logger;
    }

    private bool TryGetConnectionId(string deviceId, [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out string? connectionId)
    {
        if (_sessionCache.TryGetConnectionId(deviceId, out connectionId))
        {
            return true;
        }

        connectionId = null;
        return false;
    }

    [HttpGet("{deviceId}")]
    [RequiresPermission("inventory:view")]
    public async Task<IActionResult> GetDirectory(string deviceId, [FromQuery] string? path = null)
    {
        if (!TryGetConnectionId(deviceId, out var connectionId))
        {
            return NotFound("Device not online");
        }

        var requestId = Guid.NewGuid().ToString();
        AgentHub.ServiceRequestCompletions.TryAdd(requestId, new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously));

        await _agentHubContext.Clients.Client(connectionId).GetDirectoryContents(requestId, path ?? string.Empty);

        try
        {
            var json = await AgentHub.WaitForServiceRequestCompletion(_distributedCache, requestId, TimeSpan.FromSeconds(25));
            return json is null ? StatusCode(504, "Directory listing timed out") : Content(json, "application/json");
        }
        finally
        {
            AgentHub.ServiceRequestCompletions.TryRemove(requestId, out _);
        }
    }

    [HttpDelete("{deviceId}")]
    [RequiresPermission("inventory:delete")]
    public async Task<IActionResult> DeleteItem(string deviceId, [FromQuery] string path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return BadRequest("Path is required");
        }

        if (!TryGetConnectionId(deviceId, out var connectionId))
        {
            return NotFound("Device not online");
        }

        var requestId = Guid.NewGuid().ToString();
        AgentHub.ServiceRequestCompletions.TryAdd(requestId, new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously));

        await _agentHubContext.Clients.Client(connectionId).DeleteRemoteItem(requestId, path);

        try
        {
            var json = await AgentHub.WaitForServiceRequestCompletion(_distributedCache, requestId, TimeSpan.FromSeconds(25));
            return json is null ? StatusCode(504, "Delete operation timed out") : Content(json, "application/json");
        }
        finally
        {
            AgentHub.ServiceRequestCompletions.TryRemove(requestId, out _);
        }
    }

    [HttpGet("{deviceId}/download")]
    [RequiresPermission("remote-control:file-transfer")]
    public async Task<IActionResult> DownloadFile(string deviceId, [FromQuery] string path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return BadRequest("Path is required");
        }

        if (!TryGetConnectionId(deviceId, out var connectionId))
        {
            return NotFound("Device not online");
        }

        var requestId = Guid.NewGuid().ToString();
        AgentHub.ServiceRequestCompletions.TryAdd(requestId, new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously));

        await _agentHubContext.Clients.Client(connectionId).DownloadFileChunk(requestId, path);

        try
        {
            var resultJson = await AgentHub.WaitForServiceRequestCompletion(_distributedCache, requestId, TimeSpan.FromMinutes(10));
            if (resultJson is null)
            {
                return StatusCode(504, "File download timed out");
            }

            using var doc = JsonDocument.Parse(resultJson);
            var root = doc.RootElement;

            if (root.TryGetProperty("success", out var successProp) && !successProp.GetBoolean())
            {
                var error = root.TryGetProperty("message", out var errProp) ? errProp.GetString() : "Download failed";
                return BadRequest(error);
            }

            var base64 = root.GetProperty("data").GetString();
            var fileName = root.GetProperty("fileName").GetString() ?? Path.GetFileName(path);

            var fileBytes = Convert.FromBase64String(base64 ?? string.Empty);
            return File(fileBytes, "application/octet-stream", fileName);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to download remote file {Path} from device {DeviceId}", path, deviceId);
            return BadRequest($"Download failed: {ex.Message}");
        }
        finally
        {
            AgentHub.ServiceRequestCompletions.TryRemove(requestId, out _);
        }
    }

    [HttpPost("{deviceId}/upload")]
    [EnableRateLimiting(RatePolicyNames.FileUpload)]
    [RequiresPermission("inventory:edit")]
    [DisableRequestSizeLimit]
    [RequestFormLimits(MultipartBodyLengthLimit = AppConstants.MaxUploadFileSize)]
    public async Task<IActionResult> UploadFile(string deviceId, [FromForm] IFormFile file, [FromForm] string targetDirectory)
    {
        if (file == null || file.Length == 0)
        {
            return BadRequest("No file provided");
        }

        if (!TryGetConnectionId(deviceId, out var connectionId))
        {
            return NotFound("Device not online");
        }

        // Add file to shared storage, stamped with the verified caller organization
        // so the file can never be retrieved cross-tenant (F-04).
        if (!Request.Headers.TryGetOrganizationId(out var callerOrgId) ||
            string.IsNullOrWhiteSpace(callerOrgId))
        {
            return Forbid();
        }

        var fileId = await _dataService.AddSharedFile(file, callerOrgId);
        var transferId = Guid.NewGuid().ToString();
        // Issue a real expiring token, bound to this organization and device, so the
        // agent's authenticated fetch of the shared file from /API/FileSharing/{id}
        // succeeds only for the intended transfer (F-04).
        var expiringToken = _expiringTokenService.GetToken(Time.Now.AddMinutes(5), callerOrgId, deviceId);

        await _agentHubContext.Clients.Client(connectionId).TransferFileFromBrowserToAgent(
            transferId,
            new[] { fileId },
            User.Identity?.Name ?? "Admin",
            expiringToken,
            targetDirectory ?? string.Empty
        );

        return Ok(new { success = true, message = "File upload dispatched to remote endpoint" });
    }

    [HttpPost("{deviceId}/rename")]
    [RequiresPermission("inventory:edit")]
    public async Task<IActionResult> RenameItem(string deviceId, [FromQuery] string path, [FromQuery] string newName)
    {
        if (string.IsNullOrWhiteSpace(path) || string.IsNullOrWhiteSpace(newName))
        {
            return BadRequest("Path and newName are required");
        }

        if (!TryGetConnectionId(deviceId, out var connectionId))
        {
            return NotFound("Device not online");
        }

        var requestId = Guid.NewGuid().ToString();
        AgentHub.ServiceRequestCompletions.TryAdd(requestId, new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously));

        await _agentHubContext.Clients.Client(connectionId).RenameRemoteItem(requestId, path, newName);

        try
        {
            var json = await AgentHub.WaitForServiceRequestCompletion(_distributedCache, requestId, TimeSpan.FromSeconds(25));
            return json is null ? StatusCode(504, "Rename operation timed out") : Content(json, "application/json");
        }
        finally
        {
            AgentHub.ServiceRequestCompletions.TryRemove(requestId, out _);
        }
    }

    [HttpPost("{deviceId}/move")]
    [RequiresPermission("inventory:edit")]
    public async Task<IActionResult> MoveItem(string deviceId, [FromQuery] string sourcePath, [FromQuery] string destPath)
    {
        if (string.IsNullOrWhiteSpace(sourcePath) || string.IsNullOrWhiteSpace(destPath))
        {
            return BadRequest("SourcePath and destPath are required");
        }

        if (!TryGetConnectionId(deviceId, out var connectionId))
        {
            return NotFound("Device not online");
        }

        var requestId = Guid.NewGuid().ToString();
        AgentHub.ServiceRequestCompletions.TryAdd(requestId, new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously));

        await _agentHubContext.Clients.Client(connectionId).MoveRemoteItem(requestId, sourcePath, destPath);

        try
        {
            var json = await AgentHub.WaitForServiceRequestCompletion(_distributedCache, requestId, TimeSpan.FromSeconds(25));
            return json is null ? StatusCode(504, "Move operation timed out") : Content(json, "application/json");
        }
        finally
        {
            AgentHub.ServiceRequestCompletions.TryRemove(requestId, out _);
        }
    }

    [HttpPost("{deviceId}/copy")]
    [RequiresPermission("inventory:edit")]
    public async Task<IActionResult> CopyItem(string deviceId, [FromQuery] string sourcePath, [FromQuery] string destPath)
    {
        if (string.IsNullOrWhiteSpace(sourcePath) || string.IsNullOrWhiteSpace(destPath))
        {
            return BadRequest("SourcePath and destPath are required");
        }

        if (!TryGetConnectionId(deviceId, out var connectionId))
        {
            return NotFound("Device not online");
        }

        var requestId = Guid.NewGuid().ToString();
        AgentHub.ServiceRequestCompletions.TryAdd(requestId, new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously));

        await _agentHubContext.Clients.Client(connectionId).CopyRemoteItem(requestId, sourcePath, destPath);

        try
        {
            var json = await AgentHub.WaitForServiceRequestCompletion(_distributedCache, requestId, TimeSpan.FromSeconds(25));
            return json is null ? StatusCode(504, "Copy operation timed out") : Content(json, "application/json");
        }
        finally
        {
            AgentHub.ServiceRequestCompletions.TryRemove(requestId, out _);
        }
    }

    [HttpPost("{deviceId}/create-directory")]
    [RequiresPermission("inventory:edit")]
    public async Task<IActionResult> CreateDirectory(string deviceId, [FromQuery] string path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return BadRequest("Path is required");
        }

        if (!TryGetConnectionId(deviceId, out var connectionId))
        {
            return NotFound("Device not online");
        }

        var requestId = Guid.NewGuid().ToString();
        AgentHub.ServiceRequestCompletions.TryAdd(requestId, new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously));

        await _agentHubContext.Clients.Client(connectionId).CreateRemoteDirectory(requestId, path);

        try
        {
            var json = await AgentHub.WaitForServiceRequestCompletion(_distributedCache, requestId, TimeSpan.FromSeconds(25));
            return json is null ? StatusCode(504, "Directory creation timed out") : Content(json, "application/json");
        }
        finally
        {
            AgentHub.ServiceRequestCompletions.TryRemove(requestId, out _);
        }
    }

    [HttpPost("{deviceId}/create-file")]
    [RequiresPermission("inventory:edit")]
    public async Task<IActionResult> CreateFile(string deviceId, [FromQuery] string path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return BadRequest("Path is required");
        }

        if (!TryGetConnectionId(deviceId, out var connectionId))
        {
            return NotFound("Device not online");
        }

        var requestId = Guid.NewGuid().ToString();
        AgentHub.ServiceRequestCompletions.TryAdd(requestId, new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously));

        await _agentHubContext.Clients.Client(connectionId).CreateRemoteFile(requestId, path);

        try
        {
            var json = await AgentHub.WaitForServiceRequestCompletion(_distributedCache, requestId, TimeSpan.FromSeconds(25));
            return json is null ? StatusCode(504, "File creation timed out") : Content(json, "application/json");
        }
        finally
        {
            AgentHub.ServiceRequestCompletions.TryRemove(requestId, out _);
        }
    }
}
