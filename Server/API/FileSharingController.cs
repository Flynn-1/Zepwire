using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Zepwire.Server.Auth;
using Zepwire.Server.Extensions;
using Zepwire.Server.Services;
using Zepwire.Shared;
using RatePolicyNames = Zepwire.Server.RateLimiting.PolicyNames;

namespace Zepwire.Server.API;

[Route("api/[controller]")]
[ApiController]
public class FileSharingController : ControllerBase
{
    private readonly IDataService _dataService;
    private readonly ILogger<FileSharingController> _logger;

    public FileSharingController(IDataService dataService, ILogger<FileSharingController> logger)
    {
        _dataService = dataService;
        _logger = logger;
    }

    [HttpGet("{id}")]
    [ServiceFilter(typeof(ExpiringTokenFilter))]
    public async Task<IActionResult> Get(string id)
    {
        var sharedFileResult = await _dataService.GetSharedFiled(id);

        if (!sharedFileResult.IsSuccess)
        {
            return NotFound();
        }

        var sharedFile = sharedFileResult.Value;

        // Files without an organization (created before F-04 org-stamping) are
        // quarantined: deny access rather than allowing any tenant to download.
        if (string.IsNullOrWhiteSpace(sharedFile.OrganizationID))
        {
            _logger.LogWarning("Denying download of shared file {FileId} with no organization stamp (legacy record).", id);
            return Forbid();
        }

        if (!Request.Headers.TryGetOrganizationId(out var callerOrgId) ||
            string.IsNullOrWhiteSpace(callerOrgId) ||
            !string.Equals(sharedFile.OrganizationID, callerOrgId, StringComparison.OrdinalIgnoreCase))
        {
            return Forbid();
        }

        // When an expiring token was used, its bound organization must also match
        // the file's organization (defense in depth, F-04).
        if (HttpContext.Items.TryGetValue("ExpiringTokenContext", out var ctxObj) &&
            ctxObj is ExpiringTokenContext tokenCtx &&
            !string.IsNullOrWhiteSpace(tokenCtx.OrganizationId) &&
            !string.Equals(tokenCtx.OrganizationId, sharedFile.OrganizationID, StringComparison.OrdinalIgnoreCase))
        {
            return Forbid();
        }

        var fileContents = await _dataService.GetSharedFileContents(id);
        if (fileContents is null)
        {
            return NotFound();
        }

        var safeName = Path.GetFileName(sharedFile.FileName) ?? "download.bin";
        return File(fileContents, "application/octet-stream", safeName);
    }

    [HttpPost]
    [ServiceFilter(typeof(ExpiringTokenFilter))]
    [EnableRateLimiting(RatePolicyNames.FileUpload)]
    [RequestSizeLimit(AppConstants.MaxUploadFileSize)]
    [RequestFormLimits(MultipartBodyLengthLimit = AppConstants.MaxUploadFileSize)]
    public async Task<IActionResult> Post([FromForm] IFormFile? file, [FromForm] List<IFormFile>? files, [FromForm] string? deviceId)
    {
        var uploadFiles = new List<IFormFile>();
        if (file != null && file.Length > 0)
        {
            uploadFiles.Add(file);
        }
        if (files != null)
        {
            foreach (var f in files)
            {
                if (f != null && f.Length > 0 && !uploadFiles.Contains(f))
                {
                    uploadFiles.Add(f);
                }
            }
        }

        if (uploadFiles.Count == 0 && Request.HasFormContentType && Request.Form.Files.Count > 0)
        {
            foreach (var f in Request.Form.Files)
            {
                if (f != null && f.Length > 0 && !uploadFiles.Contains(f))
                {
                    uploadFiles.Add(f);
                }
            }
        }

        if (uploadFiles.Count == 0)
        {
            _logger.LogWarning("FileSharing upload failed: No valid file attachments found in request.");
            return BadRequest("No valid files were uploaded.");
        }

        var fileIds = new List<string>();

        // Uploads must be stamped with the verified caller organization (F-04);
        // unstamped/null-org files are no longer created.
        if (!Request.Headers.TryGetOrganizationId(out var orgId) ||
            string.IsNullOrWhiteSpace(orgId))
        {
            return Forbid();
        }

        foreach (var item in uploadFiles)
        {
            var id = await _dataService.AddSharedFile(item, orgId);
            fileIds.Add(id);
        }

        return Ok(fileIds);
    }
}
