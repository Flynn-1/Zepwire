using Microsoft.AspNetCore.Mvc;
using Zepwire.Server.Auth;
using Zepwire.Server.Services;
using Zepwire.Server.Services.Storage;
using Zepwire.Server.Extensions;
using System.IO;
using Zepwire.Shared.Entities;

namespace Zepwire.Server.API;

public class RecordingDto
{
    public string Name { get; set; } = string.Empty;
    public string FileName { get; set; } = string.Empty;
    public string DateFolder { get; set; } = string.Empty;
    public long Size { get; set; }
    public DateTime CreatedOn { get; set; }
    public string Device { get; set; } = string.Empty;
    public string Technician { get; set; } = string.Empty;
    public string StreamUrl { get; set; } = string.Empty;
    public string DownloadUrl { get; set; } = string.Empty;

    /// <summary>
    /// True for legacy v1 / unknown-format recordings (no ZREC_V2 magic).
    /// Such files are listed (never hidden) but cannot be played back: the
    /// v1 decryption path was removed. See SessionRecordingSink.
    /// </summary>
    public bool IsLegacy { get; set; }

    /// <summary>True when the file can be streamed/downloaded (v2 or plain .webm).</summary>
    public bool Playable { get; set; }
}

[ApiController]
[Route("api/[controller]")]
[ServiceFilter(typeof(ApiAuthorizationFilter))]
public class RecordingsController : ControllerBase
{
    private readonly ILogger<RecordingsController> _logger;
    private readonly IDataService _dataService;
    private readonly ISessionRecordingSink _sessionRecordingSink;
    private readonly IObjectStorage _storage;

    public RecordingsController(
        IDataService dataService,
        ISessionRecordingSink sessionRecordingSink,
        IObjectStorage storage,
        ILogger<RecordingsController> logger)
    {
        _dataService = dataService;
        _sessionRecordingSink = sessionRecordingSink;
        _storage = storage;
        _logger = logger;
    }

    [HttpGet]
    [RequiresPermission("remote-control:view")]
    public async Task<IActionResult> GetRecordings([FromQuery] string? deviceId = null)
    {
        try
        {
            var (user, orgId) = await ResolveUserAndOrg();
            if (user == null || string.IsNullOrWhiteSpace(orgId))
            {
                return Unauthorized();
            }

            var isAdmin = user.IsAdministrator || 
                          (user.UserOptions?.Role != null && user.UserOptions.Role.Equals("IT Administrator", StringComparison.OrdinalIgnoreCase));

            string? deviceMachineName = null;
            string? deviceSerialNumber = null;
            if (!string.IsNullOrWhiteSpace(deviceId))
            {
                var deviceResult = await _dataService.GetDevice(orgId, deviceId);
                if (deviceResult.IsSuccess && deviceResult.Value != null)
                {
                    deviceMachineName = deviceResult.Value.DeviceName;
                    deviceSerialNumber = deviceResult.Value.SerialNumber;
                }
            }

            var safeOrg = Path.GetFileName(orgId);
            var objects = await _storage.ListAsync($"recordings/{safeOrg}/");
            var files = objects
                .Where(o => o.Key.EndsWith(".webm", StringComparison.OrdinalIgnoreCase) || o.Key.EndsWith(".webm.enc", StringComparison.OrdinalIgnoreCase))
                .ToList();

            var results = new List<RecordingDto>();

            foreach (var obj in files)
            {
                // Key layout: recordings/{org}/{dateFolder}/{fileName}
                var keyParts = obj.Key.Split('/');
                var dateFolder = keyParts.Length >= 2 ? keyParts[^2] : string.Empty;
                var fileName = keyParts[^1];

                // Parse: {yyyy-MM-dd_HH-mm-ss}_{safeDevice}_{safeTechnician}.webm[.enc]
                var cleanName = fileName;
                if (cleanName.EndsWith(".enc", StringComparison.OrdinalIgnoreCase))
                {
                    cleanName = Path.GetFileNameWithoutExtension(cleanName);
                }
                if (cleanName.EndsWith(".webm", StringComparison.OrdinalIgnoreCase))
                {
                    cleanName = Path.GetFileNameWithoutExtension(cleanName);
                }

                var parts = cleanName.Split('_');
                var technician = "Unknown";
                var device = "Unknown";

                if (parts.Length >= 4)
                {
                    technician = parts[^1];
                    device = string.Join("_", parts.Skip(2).Take(parts.Length - 3));
                }
                else if (parts.Length == 3)
                {
                    technician = parts[2];
                    device = parts[1];
                }
                else if (parts.Length == 2)
                {
                    device = parts[1];
                }

                // RBAC: Standard technicians can only see their own recordings. Org Admins can see all.
                if (!isAdmin)
                {
                    var isOwnSession = string.Equals(technician, user.UserName, StringComparison.OrdinalIgnoreCase) ||
                                       string.Equals(technician, user.Email, StringComparison.OrdinalIgnoreCase);
                    if (!isOwnSession)
                    {
                        continue;
                    }
                }

                // Optional device filter
                if (!string.IsNullOrWhiteSpace(deviceId))
                {
                    var matchesFilter = device.Contains(deviceId, StringComparison.OrdinalIgnoreCase) ||
                                        fileName.Contains(deviceId, StringComparison.OrdinalIgnoreCase) ||
                                        (!string.IsNullOrWhiteSpace(deviceMachineName) && (device.Contains(deviceMachineName, StringComparison.OrdinalIgnoreCase) || fileName.Contains(deviceMachineName, StringComparison.OrdinalIgnoreCase))) ||
                                        (!string.IsNullOrWhiteSpace(deviceSerialNumber) && (device.Contains(deviceSerialNumber, StringComparison.OrdinalIgnoreCase) || fileName.Contains(deviceSerialNumber, StringComparison.OrdinalIgnoreCase)));
                    if (!matchesFilter)
                    {
                        continue;
                    }
                }

                // FU6: classify by header (8-byte range read). Legacy v1/unknown
                // files stay listed with IsLegacy=true/Playable=false rather
                // than being hidden; the frontend ignores unknown fields.
                var format = await _sessionRecordingSink.ClassifyRecordingAsync(obj.Key);
                var playable = format != RecordingFormat.LegacyOrUnknown;

                results.Add(new RecordingDto
                {
                    Name = cleanName,
                    FileName = fileName,
                    DateFolder = dateFolder,
                    Size = obj.Size,
                    CreatedOn = obj.LastModified.UtcDateTime,
                    Device = device,
                    Technician = technician,
                    StreamUrl = $"/api/Recordings/stream/{Uri.EscapeDataString(dateFolder)}/{Uri.EscapeDataString(fileName)}",
                    DownloadUrl = $"/api/Recordings/download/{Uri.EscapeDataString(dateFolder)}/{Uri.EscapeDataString(fileName)}",
                    IsLegacy = !playable,
                    Playable = playable
                });
            }

            return Ok(results.OrderByDescending(x => x.CreatedOn));
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error while listing recordings.");
            return StatusCode(500, "Internal server error");
        }
    }

    [HttpGet("stream/{dateFolder}/{fileName}")]
    [RequiresPermission("remote-control:view")]
    public async Task<IActionResult> StreamRecording(string dateFolder, string fileName)
    {
        try
        {
            var (user, orgId) = await ResolveUserAndOrg();
            if (user == null || string.IsNullOrWhiteSpace(orgId))
            {
                return Unauthorized();
            }

            var safeDateFolder = Path.GetFileName(dateFolder);
            var safeFileName = Path.GetFileName(fileName);

            var isAdmin = user.IsAdministrator || 
                          (user.UserOptions?.Role != null && user.UserOptions.Role.Equals("IT Administrator", StringComparison.OrdinalIgnoreCase));

            // Verify technician ownership if not admin
            if (!isAdmin)
            {
                var cleanName = safeFileName;
                if (cleanName.EndsWith(".enc", StringComparison.OrdinalIgnoreCase)) cleanName = Path.GetFileNameWithoutExtension(cleanName);
                if (cleanName.EndsWith(".webm", StringComparison.OrdinalIgnoreCase)) cleanName = Path.GetFileNameWithoutExtension(cleanName);
                var parts = cleanName.Split('_');
                var technician = parts.Length >= 4 ? parts[^1] : (parts.Length == 3 ? parts[2] : "");
                var isOwn = string.Equals(technician, user.UserName, StringComparison.OrdinalIgnoreCase) ||
                            string.Equals(technician, user.Email, StringComparison.OrdinalIgnoreCase);
                if (!isOwn)
                {
                    return Forbid();
                }
            }

            try
            {
                var stream = await _sessionRecordingSink.GetDecryptedStreamAsync(orgId, safeDateFolder, safeFileName);
                return File(stream, "video/webm", enableRangeProcessing: true);
            }
            catch (FileNotFoundException)
            {
                return NotFound("Recording file not found.");
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error while streaming recording.");
            return StatusCode(500, "Internal server error");
        }
    }

    [HttpGet("download/{dateFolder}/{fileName}")]
    [RequiresPermission("remote-control:view")]
    public async Task<IActionResult> DownloadRecording(string dateFolder, string fileName)
    {
        try
        {
            var (user, orgId) = await ResolveUserAndOrg();
            if (user == null || string.IsNullOrWhiteSpace(orgId))
            {
                return Unauthorized();
            }

            var safeDateFolder = Path.GetFileName(dateFolder);
            var safeFileName = Path.GetFileName(fileName);

            var isAdmin = user.IsAdministrator || 
                          (user.UserOptions?.Role != null && user.UserOptions.Role.Equals("IT Administrator", StringComparison.OrdinalIgnoreCase));

            // Verify technician ownership if not admin
            if (!isAdmin)
            {
                var cleanName = safeFileName;
                if (cleanName.EndsWith(".enc", StringComparison.OrdinalIgnoreCase)) cleanName = Path.GetFileNameWithoutExtension(cleanName);
                if (cleanName.EndsWith(".webm", StringComparison.OrdinalIgnoreCase)) cleanName = Path.GetFileNameWithoutExtension(cleanName);
                var parts = cleanName.Split('_');
                var technician = parts.Length >= 4 ? parts[^1] : (parts.Length == 3 ? parts[2] : "");
                var isOwn = string.Equals(technician, user.UserName, StringComparison.OrdinalIgnoreCase) ||
                            string.Equals(technician, user.Email, StringComparison.OrdinalIgnoreCase);
                if (!isOwn)
                {
                    return Forbid();
                }
            }

            try
            {
                var stream = await _sessionRecordingSink.GetDecryptedStreamAsync(orgId, safeDateFolder, safeFileName);
                var downloadName = safeFileName.EndsWith(".enc", StringComparison.OrdinalIgnoreCase)
                    ? Path.GetFileNameWithoutExtension(safeFileName)
                    : safeFileName;

                return File(stream, "video/webm", downloadName);
            }
            catch (FileNotFoundException)
            {
                return NotFound("Recording file not found.");
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error while downloading recording.");
            return StatusCode(500, "Internal server error");
        }
    }

    private async Task<(ZepwireUser? User, string? OrgId)> ResolveUserAndOrg()
    {
        if (User.Identity?.IsAuthenticated != true)
        {
            return (null, null);
        }

        var userResult = await _dataService.GetUserByName(User.Identity.Name ?? "");
        if (!userResult.IsSuccess || userResult.Value == null)
        {
            return (null, null);
        }

        var user = userResult.Value;
        var orgId = user.OrganizationID;

        if (string.IsNullOrWhiteSpace(orgId))
        {
            if (Request.Headers.TryGetOrganizationId(out var headerOrg) && !string.IsNullOrWhiteSpace(headerOrg))
            {
                orgId = headerOrg;
            }
        }

        return (user, orgId);
    }
}
