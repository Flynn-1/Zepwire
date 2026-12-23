using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Zepwire.Server.Auth;
using Zepwire.Server.Data;
using Zepwire.Server.Extensions;
using Zepwire.Shared.Entities;

namespace Zepwire.Server.API;

public sealed class DeviceEnrollmentPolicyRecord
{
    public string OrganizationId { get; set; } = string.Empty;
    public string Mode { get; set; } = "manual";
    public DateTimeOffset UpdatedAtUtc { get; set; }
}

public sealed class UpdateDeviceEnrollmentPolicyRequest
{
    public string Mode { get; set; } = "manual";
}

[ApiController]
[Route("api/[controller]")]
[IgnoreAntiforgeryToken]
public class DeviceEnrollmentPolicyController : ControllerBase
{
    private const string KeyPrefix = "org-enrollment-policy:";
    private readonly IAppDbFactory _appDbFactory;
    private readonly ILogger<DeviceEnrollmentPolicyController> _logger;

    public DeviceEnrollmentPolicyController(
        IAppDbFactory appDbFactory,
        ILogger<DeviceEnrollmentPolicyController> logger)
    {
        _appDbFactory = appDbFactory;
        _logger = logger;
    }

    public static Guid ToOrgKey(string organizationId)
    {
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(KeyPrefix + organizationId.Trim().ToLowerInvariant()));
        var bytes = new byte[16];
        Array.Copy(hash, bytes, 16);
        return new Guid(bytes);
    }

    public static async Task<bool> IsAutoApproveEnabledAsync(AppDb db, string? organizationId)
    {
        if (string.IsNullOrWhiteSpace(organizationId))
        {
            return false;
        }

        var key = ToOrgKey(organizationId);
        var kv = await db.KeyValueRecords.AsNoTracking()
            .FirstOrDefaultAsync(r => r.Key == key);
        if (kv == null || string.IsNullOrWhiteSpace(kv.Value))
        {
            return false;
        }

        var record = JsonSerializer.Deserialize<DeviceEnrollmentPolicyRecord>(kv.Value);
        return string.Equals(record?.Mode, "auto", StringComparison.OrdinalIgnoreCase);
    }

    [HttpGet]
    [ServiceFilter(typeof(ApiAuthorizationFilter))]
    [RequiresPermission("organization")]
    public async Task<IActionResult> GetPolicy(CancellationToken cancellationToken)
    {
        if (!Request.Headers.TryGetOrganizationId(out var orgId) || string.IsNullOrWhiteSpace(orgId))
        {
            return Unauthorized();
        }

        using var db = _appDbFactory.GetContext();
        var key = ToOrgKey(orgId);
        var kv = await db.KeyValueRecords.AsNoTracking()
            .FirstOrDefaultAsync(r => r.Key == key, cancellationToken);

        if (kv == null || string.IsNullOrWhiteSpace(kv.Value))
        {
            return Ok(new { mode = "manual", updatedAtUtc = (DateTimeOffset?)null });
        }

        var record = JsonSerializer.Deserialize<DeviceEnrollmentPolicyRecord>(kv.Value);
        var mode = string.Equals(record?.Mode, "auto", StringComparison.OrdinalIgnoreCase) ? "auto" : "manual";
        return Ok(new { mode, updatedAtUtc = record?.UpdatedAtUtc });
    }

    [HttpPut]
    [ServiceFilter(typeof(ApiAuthorizationFilter))]
    [RequiresPermission("organization")]
    public async Task<IActionResult> UpdatePolicy(
        [FromBody] UpdateDeviceEnrollmentPolicyRequest request,
        CancellationToken cancellationToken)
    {
        if (!Request.Headers.TryGetOrganizationId(out var orgId) || string.IsNullOrWhiteSpace(orgId))
        {
            return Unauthorized();
        }

        var mode = string.Equals(request?.Mode, "auto", StringComparison.OrdinalIgnoreCase) ? "auto" : "manual";
        var record = new DeviceEnrollmentPolicyRecord
        {
            OrganizationId = orgId,
            Mode = mode,
            UpdatedAtUtc = DateTimeOffset.UtcNow
        };

        using var db = _appDbFactory.GetContext();
        var key = ToOrgKey(orgId);
        var kv = await db.KeyValueRecords.FirstOrDefaultAsync(r => r.Key == key, cancellationToken);
        var serialized = JsonSerializer.Serialize(record);
        if (kv == null)
        {
            db.KeyValueRecords.Add(new KeyValueRecord { Key = key, Value = serialized });
        }
        else
        {
            kv.Value = serialized;
        }

        await db.SaveChangesAsync(cancellationToken);
        _logger.LogInformation("Updated device enrollment policy for org {OrgId} to {Mode}.", orgId, mode);
        return Ok(new { mode = record.Mode, updatedAtUtc = record.UpdatedAtUtc });
    }
}
