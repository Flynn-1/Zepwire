using Microsoft.AspNetCore.Authorization;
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

public sealed class UninstallProtectionRecord
{
    public string OrganizationId { get; set; } = string.Empty;
    public bool Enabled { get; set; }
    public string? SaltBase64 { get; set; }
    public string? HashBase64 { get; set; }
    public DateTimeOffset UpdatedAtUtc { get; set; }
}

public sealed class UpdateUninstallProtectionRequest
{
    public bool Enabled { get; set; }
    /// <summary>New plain-text uninstall token/password. Leave empty to keep existing token when toggling.</summary>
    public string? Token { get; set; }
    /// <summary>Set true to wipe the stored token completely.</summary>
    public bool ClearToken { get; set; }
}

public sealed class VerifyUninstallTokenRequest
{
    public string OrganizationId { get; set; } = string.Empty;
    public string Token { get; set; } = string.Empty;
}

/// <summary>
/// Per-organization agent uninstall tamper protection.
/// Stores a salted PBKDF2-SHA256 hash inside KeyValueRecords (zero DB migration risk
/// across SQLite, PostgreSQL, and SQL Server).
/// Remote uninstall from the admin dashboard bypasses this token; manual uninstall
/// via Uninstall Zepwire.app validates it (plus macOS admin privileges).
/// </summary>
[ApiController]
[Route("api/[controller]")]
[IgnoreAntiforgeryToken]
public class UninstallProtectionController : ControllerBase
{
    private const string KeyPrefix = "org-uninstall-protection:";
    private const int Pbkdf2Iterations = 100_000;
    private readonly IAppDbFactory _appDbFactory;
    private readonly ILogger<UninstallProtectionController> _logger;

    public UninstallProtectionController(
        IAppDbFactory appDbFactory,
        ILogger<UninstallProtectionController> logger)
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

    private static string HashToken(string token, byte[] salt)
    {
        var derived = Rfc2898DeriveBytes.Pbkdf2(
            Encoding.UTF8.GetBytes(token),
            salt,
            Pbkdf2Iterations,
            HashAlgorithmName.SHA256,
            32);
        return Convert.ToBase64String(derived);
    }

    [HttpGet]
    [ServiceFilter(typeof(ApiAuthorizationFilter))]
    [RequiresPermission("organization")]
    public async Task<IActionResult> GetSettings(CancellationToken cancellationToken)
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
            return Ok(new { enabled = false, hasToken = false, updatedAtUtc = (DateTimeOffset?)null });
        }

        var record = JsonSerializer.Deserialize<UninstallProtectionRecord>(kv.Value);
        return Ok(new
        {
            enabled = record?.Enabled ?? false,
            hasToken = !string.IsNullOrWhiteSpace(record?.HashBase64),
            updatedAtUtc = record?.UpdatedAtUtc
        });
    }

    [HttpPut]
    [ServiceFilter(typeof(ApiAuthorizationFilter))]
    [RequiresPermission("organization")]
    public async Task<IActionResult> UpdateSettings(
        [FromBody] UpdateUninstallProtectionRequest request,
        CancellationToken cancellationToken)
    {
        if (!Request.Headers.TryGetOrganizationId(out var orgId) || string.IsNullOrWhiteSpace(orgId))
        {
            return Unauthorized();
        }

        using var db = _appDbFactory.GetContext();
        var key = ToOrgKey(orgId);
        var kv = await db.KeyValueRecords.FirstOrDefaultAsync(r => r.Key == key, cancellationToken);

        UninstallProtectionRecord record = new() { OrganizationId = orgId };
        if (kv != null && !string.IsNullOrWhiteSpace(kv.Value))
        {
            record = JsonSerializer.Deserialize<UninstallProtectionRecord>(kv.Value) ?? record;
        }

        if (request.ClearToken)
        {
            record.SaltBase64 = null;
            record.HashBase64 = null;
            record.Enabled = false;
        }
        else
        {
            if (!string.IsNullOrWhiteSpace(request.Token))
            {
                if (request.Token.Trim().Length < 8)
                {
                    return BadRequest("Uninstall token/password must be at least 8 characters.");
                }
                var salt = RandomNumberGenerator.GetBytes(16);
                record.SaltBase64 = Convert.ToBase64String(salt);
                record.HashBase64 = HashToken(request.Token.Trim(), salt);
            }

            if (request.Enabled && string.IsNullOrWhiteSpace(record.HashBase64))
            {
                return BadRequest("Set an uninstall token/password before enabling tamper protection.");
            }

            record.Enabled = request.Enabled;
        }

        record.OrganizationId = orgId;
        record.UpdatedAtUtc = DateTimeOffset.UtcNow;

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
        _logger.LogInformation("Updated uninstall protection for org {OrgId} (enabled={Enabled}, hasToken={HasToken}).",
            orgId, record.Enabled, !string.IsNullOrWhiteSpace(record.HashBase64));

        return Ok(new
        {
            enabled = record.Enabled,
            hasToken = !string.IsNullOrWhiteSpace(record.HashBase64),
            updatedAtUtc = record.UpdatedAtUtc
        });
    }

    [HttpPost("verify")]
    [AllowAnonymous]
    public async Task<IActionResult> VerifyToken(
        [FromBody] VerifyUninstallTokenRequest request,
        CancellationToken cancellationToken)
    {
        if (request == null || string.IsNullOrWhiteSpace(request.OrganizationId))
        {
            return BadRequest("OrganizationId is required.");
        }

        using var db = _appDbFactory.GetContext();
        var key = ToOrgKey(request.OrganizationId);
        var kv = await db.KeyValueRecords.AsNoTracking()
            .FirstOrDefaultAsync(r => r.Key == key, cancellationToken);

        if (kv == null || string.IsNullOrWhiteSpace(kv.Value))
        {
            return Ok(new { required = false, valid = true });
        }

        var record = JsonSerializer.Deserialize<UninstallProtectionRecord>(kv.Value);
        if (record == null || !record.Enabled || string.IsNullOrWhiteSpace(record.SaltBase64) || string.IsNullOrWhiteSpace(record.HashBase64))
        {
            return Ok(new { required = false, valid = true });
        }

        if (string.IsNullOrWhiteSpace(request.Token))
        {
            return Ok(new { required = true, valid = false });
        }

        var salt = Convert.FromBase64String(record.SaltBase64);
        var computed = Convert.FromBase64String(HashToken(request.Token.Trim(), salt));
        var expected = Convert.FromBase64String(record.HashBase64);
        var match = CryptographicOperations.FixedTimeEquals(computed, expected);

        return Ok(new { required = true, valid = match });
    }
}
