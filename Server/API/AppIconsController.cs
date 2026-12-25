using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SkiaSharp;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Zepwire.Server.Data;
using Zepwire.Server.Services.Storage;
using Zepwire.Shared.Entities;

namespace Zepwire.Server.API;

public sealed class GlobalAppIconMetadata
{
    public string Id { get; set; } = string.Empty;
    public string NormalizedName { get; set; } = string.Empty;
    public string DisplayName { get; set; } = string.Empty;
    public string? BundleId { get; set; }
    public string? Publisher { get; set; }
    public string Sha256Hash { get; set; } = string.Empty;
    public string StorageKey { get; set; } = string.Empty;
    public string ContentType { get; set; } = "image/png";
    public string? SourceOS { get; set; }
    public bool IsAdminLocked { get; set; }
    public DateTimeOffset UpdatedAtUtc { get; set; }
}

public sealed class GlobalAppIconSubmitRequest
{
    public string AppName { get; set; } = string.Empty;
    public string? BundleId { get; set; }
    public string? Publisher { get; set; }
    public string? SourceOS { get; set; }
    public string IconBase64 { get; set; } = string.Empty;
}

/// <summary>
/// Spoof-safe, content-addressed Global App Icon Library.
/// Builds itself automatically as enrolled devices submit icons for missing apps.
/// Storage keys are opaque SHA-256 hashes (never derived from raw app names).
/// Metadata is stored in existing KeyValueRecords so no DB migration is required
/// across SQLite, PostgreSQL, or SQL Server.
/// </summary>
[ApiController]
[Route("api/[controller]")]
[IgnoreAntiforgeryToken]
public class AppIconsController : ControllerBase
{
    private const int MaxRawUploadBytes = 256 * 1024; // 256 KB raw safety cap
    private const int TargetIconSize = 128;
    private const string KeyPrefix = "global-app-icon:";
    private static readonly Regex SafeSlugRegex = new("[^a-z0-9]+", RegexOptions.Compiled);

    private readonly IAppDbFactory _appDbFactory;
    private readonly IObjectStorage _objectStorage;
    private readonly ILogger<AppIconsController> _logger;

    public AppIconsController(
        IAppDbFactory appDbFactory,
        IObjectStorage objectStorage,
        ILogger<AppIconsController> logger)
    {
        _appDbFactory = appDbFactory;
        _objectStorage = objectStorage;
        _logger = logger;
    }

    /// <summary>
    /// Lookup key for an app: prefers strong BundleId (e.g. com.google.Chrome)
    /// when provided, otherwise falls back to strictly ASCII normalized name.
    /// </summary>
    public static string NormalizeKey(string? appName, string? bundleId = null)
    {
        if (!string.IsNullOrWhiteSpace(bundleId))
        {
            var bundleSlug = SafeSlugRegex.Replace(bundleId.Trim().ToLowerInvariant(), "-").Trim('-');
            if (!string.IsNullOrEmpty(bundleSlug))
            {
                return $"bundle:{bundleSlug}";
            }
        }

        var nameSlug = SafeSlugRegex.Replace((appName ?? string.Empty).Trim().ToLowerInvariant(), "-").Trim('-');
        return string.IsNullOrEmpty(nameSlug) ? string.Empty : $"name:{nameSlug}";
    }

    public static Guid ToDeterministicGuid(string normalizedKey)
    {
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(KeyPrefix + normalizedKey));
        var guidBytes = new byte[16];
        Array.Copy(hash, guidBytes, 16);
        return new Guid(guidBytes);
    }

    [HttpGet("{keyId:guid}")]
    [AllowAnonymous]
    [ResponseCache(Duration = 604800, Location = ResponseCacheLocation.Any)]
    public async Task<IActionResult> GetIcon(Guid keyId, CancellationToken cancellationToken)
    {
        using var db = _appDbFactory.GetContext();
        var record = await db.KeyValueRecords.AsNoTracking()
            .FirstOrDefaultAsync(r => r.Key == keyId, cancellationToken);

        if (record == null || string.IsNullOrWhiteSpace(record.Value))
        {
            return NotFound();
        }

        var meta = JsonSerializer.Deserialize<GlobalAppIconMetadata>(record.Value);
        if (meta == null || string.IsNullOrWhiteSpace(meta.StorageKey))
        {
            return NotFound();
        }

        var etag = $"\"{meta.Sha256Hash}\"";
        if (Request.Headers.IfNoneMatch.ToString().Contains(etag, StringComparison.Ordinal))
        {
            return StatusCode(StatusCodes.Status304NotModified);
        }

        var stream = await _objectStorage.GetAsync(meta.StorageKey, cancellationToken);
        if (stream == null)
        {
            return NotFound();
        }

        Response.Headers.ETag = etag;
        return File(stream, "image/png");
    }

    [HttpGet("lookup")]
    public async Task<IActionResult> Lookup([FromQuery] string? appName, [FromQuery] string? bundleId, CancellationToken cancellationToken)
    {
        var normKey = NormalizeKey(appName, bundleId);
        if (string.IsNullOrEmpty(normKey))
        {
            return BadRequest("appName or bundleId is required.");
        }

        using var db = _appDbFactory.GetContext();
        var lookupGuid = ToDeterministicGuid(normKey);
        var record = await db.KeyValueRecords.AsNoTracking()
            .FirstOrDefaultAsync(r => r.Key == lookupGuid, cancellationToken);

        if (record == null && !string.IsNullOrWhiteSpace(bundleId) && !string.IsNullOrWhiteSpace(appName))
        {
            var fallbackGuid = ToDeterministicGuid(NormalizeKey(appName));
            record = await db.KeyValueRecords.AsNoTracking()
                .FirstOrDefaultAsync(r => r.Key == fallbackGuid, cancellationToken);
        }

        if (record == null || string.IsNullOrWhiteSpace(record.Value))
        {
            return Ok(new { exists = false });
        }

        var meta = JsonSerializer.Deserialize<GlobalAppIconMetadata>(record.Value);
        if (meta == null)
        {
            return Ok(new { exists = false });
        }

        return Ok(new
        {
            exists = true,
            iconUrl = $"/api/AppIcons/{record.Key}",
            sha256Hash = meta.Sha256Hash,
            isAdminLocked = meta.IsAdminLocked
        });
    }

    [HttpPost("submit")]
    [RequestSizeLimit(MaxRawUploadBytes + 65536)]
    public async Task<IActionResult> Submit([FromBody] GlobalAppIconSubmitRequest request, CancellationToken cancellationToken)
    {
        if (request == null || string.IsNullOrWhiteSpace(request.IconBase64) ||
            (string.IsNullOrWhiteSpace(request.AppName) && string.IsNullOrWhiteSpace(request.BundleId)))
        {
            return BadRequest("AppName or BundleId and IconBase64 are required.");
        }

        var normKey = NormalizeKey(request.AppName, request.BundleId);
        if (string.IsNullOrEmpty(normKey))
        {
            return BadRequest("Unable to normalize app identity.");
        }

        byte[] rawBytes;
        try
        {
            var base64 = request.IconBase64.Trim();
            var commaIdx = base64.IndexOf(',');
            if (commaIdx >= 0) base64 = base64[(commaIdx + 1)..];
            rawBytes = Convert.FromBase64String(base64);
        }
        catch (FormatException)
        {
            return BadRequest("Invalid base64 image payload.");
        }

        if (rawBytes.Length == 0)
        {
            return BadRequest("Empty image payload.");
        }

        if (rawBytes.Length > MaxRawUploadBytes)
        {
            return StatusCode(StatusCodes.Status413PayloadTooLarge, "Icon exceeds 256 KB upload limit.");
        }

        if (!IsValidRasterHeader(rawBytes))
        {
            return BadRequest("Only PNG and JPEG icons are accepted (SVG is disallowed).");
        }

        using var db = _appDbFactory.GetContext();
        var recordKey = ToDeterministicGuid(normKey);
        var existing = await db.KeyValueRecords.FirstOrDefaultAsync(r => r.Key == recordKey, cancellationToken);
        if (existing != null && !string.IsNullOrWhiteSpace(existing.Value))
        {
            var existingMeta = JsonSerializer.Deserialize<GlobalAppIconMetadata>(existing.Value);
            if (existingMeta != null)
            {
                // First valid icon wins (and admin-locked icons can never be overwritten by agents).
                return Ok(new
                {
                    success = true,
                    deduplicated = true,
                    iconUrl = $"/api/AppIcons/{recordKey}",
                    sha256Hash = existingMeta.Sha256Hash
                });
            }
        }

        // Re-encode to clean 128x128 PNG to strip metadata/EXIF and block polyglot payloads.
        var cleanPng = ReencodeToCleanPng(rawBytes, TargetIconSize);
        if (cleanPng == null || cleanPng.Length == 0)
        {
            return BadRequest("Failed to decode image payload.");
        }

        var sha256 = Convert.ToHexString(SHA256.HashData(cleanPng)).ToLowerInvariant();
        var storageKey = $"app-icons/{sha256}.png";

        if (!await _objectStorage.ExistsAsync(storageKey, cancellationToken))
        {
            await using var ms = new MemoryStream(cleanPng);
            await _objectStorage.PutAsync(storageKey, ms, "image/png", cancellationToken);
        }

        var meta = new GlobalAppIconMetadata
        {
            Id = recordKey.ToString(),
            NormalizedName = normKey,
            DisplayName = (request.AppName ?? request.BundleId ?? string.Empty).Trim(),
            BundleId = string.IsNullOrWhiteSpace(request.BundleId) ? null : request.BundleId.Trim(),
            Publisher = string.IsNullOrWhiteSpace(request.Publisher) ? null : request.Publisher.Trim(),
            Sha256Hash = sha256,
            StorageKey = storageKey,
            ContentType = "image/png",
            SourceOS = string.IsNullOrWhiteSpace(request.SourceOS) ? null : request.SourceOS.Trim(),
            IsAdminLocked = false,
            UpdatedAtUtc = DateTimeOffset.UtcNow
        };

        var json = JsonSerializer.Serialize(meta);
        if (existing == null)
        {
            db.KeyValueRecords.Add(new KeyValueRecord { Key = recordKey, Value = json });
        }
        else
        {
            existing.Value = json;
        }

        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException)
        {
            // Concurrent first-writer race: another device submitted this icon first.
            return Ok(new
            {
                success = true,
                deduplicated = true,
                iconUrl = $"/api/AppIcons/{recordKey}",
                sha256Hash = sha256
            });
        }

        // Also index under the normalized display name when submitted via BundleId,
        // so other orgs creating the same app by name inherit the icon automatically
        // without duplicating the image file. Never overwrite existing/admin-locked icons.
        if (!string.IsNullOrWhiteSpace(request.BundleId) && !string.IsNullOrWhiteSpace(request.AppName))
        {
            var nameKey = NormalizeKey(request.AppName);
            if (!string.IsNullOrEmpty(nameKey) && nameKey != normKey)
            {
                var nameGuid = ToDeterministicGuid(nameKey);
                var existingName = await db.KeyValueRecords.AsNoTracking()
                    .FirstOrDefaultAsync(r => r.Key == nameGuid, cancellationToken);
                if (existingName == null)
                {
                    var aliasMeta = new GlobalAppIconMetadata
                    {
                        Id = nameGuid.ToString(),
                        NormalizedName = nameKey,
                        DisplayName = meta.DisplayName,
                        BundleId = meta.BundleId,
                        Publisher = meta.Publisher,
                        Sha256Hash = meta.Sha256Hash,
                        StorageKey = meta.StorageKey,
                        ContentType = meta.ContentType,
                        SourceOS = meta.SourceOS,
                        IsAdminLocked = false,
                        UpdatedAtUtc = meta.UpdatedAtUtc
                    };
                    db.KeyValueRecords.Add(new KeyValueRecord { Key = nameGuid, Value = JsonSerializer.Serialize(aliasMeta) });
                    try
                    {
                        await db.SaveChangesAsync(cancellationToken);
                    }
                    catch (DbUpdateException) { }
                }
            }
        }

        var safeDisplayName = (meta.DisplayName ?? string.Empty).Replace("\r", string.Empty).Replace("\n", string.Empty);
        var safeNormKey = (normKey ?? string.Empty).Replace("\r", string.Empty).Replace("\n", string.Empty);
        _logger.LogInformation("Stored global app icon '{DisplayName}' ({Key}) -> {StorageKey}", safeDisplayName, safeNormKey, storageKey);
        return Ok(new
        {
            success = true,
            deduplicated = false,
            iconUrl = $"/api/AppIcons/{recordKey}",
            sha256Hash = sha256
        });
    }

    private static bool IsValidRasterHeader(byte[] bytes)
    {
        if (bytes.Length < 8) return false;
        // PNG
        if (bytes[0] == 0x89 && bytes[1] == 0x50 && bytes[2] == 0x4E && bytes[3] == 0x47 &&
            bytes[4] == 0x0D && bytes[5] == 0x0A && bytes[6] == 0x1A && bytes[7] == 0x0A)
        {
            return true;
        }
        // JPEG
        return bytes[0] == 0xFF && bytes[1] == 0xD8 && bytes[2] == 0xFF;
    }

    private static byte[]? ReencodeToCleanPng(byte[] rawBytes, int maxDim)
    {
        using var original = SKBitmap.Decode(rawBytes);
        if (original == null || original.Width <= 0 || original.Height <= 0)
        {
            return null;
        }

        var scale = Math.Min(1.0, (double)maxDim / Math.Max(original.Width, original.Height));
        var width = Math.Max(1, (int)Math.Round(original.Width * scale));
        var height = Math.Max(1, (int)Math.Round(original.Height * scale));

        using var target = (width == original.Width && height == original.Height)
            ? original.Copy()
            : original.Resize(new SKImageInfo(width, height), new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear));

        if (target == null) return null;

        using var image = SKImage.FromBitmap(target);
        using var data = image.Encode(SKEncodedImageFormat.Png, 90);
        return data?.ToArray();
    }
}
