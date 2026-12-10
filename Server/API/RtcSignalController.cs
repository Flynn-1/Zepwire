using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Caching.Distributed;
using Zepwire.Server.Auth;
using Zepwire.Server.Extensions;
using System.Text.Json;

namespace Zepwire.Server.API;

/// <summary>
/// Distributed WebRTC SDP offer/answer relay for screen share signaling.
/// Stores SDP payloads in distributed cache (Redis) for cross-node multi-instance support.
/// </summary>
[ApiController]
[Route("api/[controller]")]
[EnableRateLimiting(RateLimiting.PolicyNames.RtcSignal)]
[ServiceFilter(typeof(ApiAuthorizationFilter))]
[ValidateDeviceAccess("assetId")]
[RequiresPermission("remote-control:connect")]
public class RtcSignalController : ControllerBase
{
    private static readonly TimeSpan SignalTtl = TimeSpan.FromMinutes(5);
    private readonly IDistributedCache _cache;
    private readonly ILogger<RtcSignalController> _logger;

    public RtcSignalController(IDistributedCache cache, ILogger<RtcSignalController> logger)
    {
        _cache = cache;
        _logger = logger;
    }

    [HttpGet("{assetId}")]
    public async Task<IActionResult> Get(string assetId)
    {
        var orgId = GetAuthorizedOrgId();
        var presenterKey = BuildKey(orgId, assetId, "presenter");
        var viewerKey = BuildKey(orgId, assetId, "viewer");

        var presenterSignal = await _cache.GetStringAsync(presenterKey);
        if (!string.IsNullOrEmpty(presenterSignal))
        {
            return Content(presenterSignal, "application/json");
        }

        var viewerSignal = await _cache.GetStringAsync(viewerKey);
        if (!string.IsNullOrEmpty(viewerSignal))
        {
            return Content(viewerSignal, "application/json");
        }

        return Ok(new { });
    }

    [HttpGet("{assetId}/{role}")]
    public async Task<IActionResult> GetByRole(string assetId, string role)
    {
        var normalizedRole = role.ToLowerInvariant();
        if (normalizedRole != "presenter" && normalizedRole != "viewer")
        {
            return BadRequest("role must be 'presenter' or 'viewer'.");
        }

        var key = BuildKey(GetAuthorizedOrgId(), assetId, normalizedRole);
        var signal = await _cache.GetStringAsync(key);
        if (!string.IsNullOrEmpty(signal))
        {
            return Content(signal, "application/json");
        }
        return Ok(new { });
    }

    [HttpPost("{assetId}")]
    public async Task<IActionResult> Post(string assetId, [FromBody] RtcSignalPayload payload)
    {
        if (payload is null || string.IsNullOrWhiteSpace(payload.Role) || payload.Sdp is null)
        {
            return BadRequest("Payload must include 'role' and 'sdp'.");
        }

        var role = payload.Role.ToLowerInvariant();
        if (role != "presenter" && role != "viewer")
        {
            return BadRequest("role must be 'presenter' or 'viewer'.");
        }

        var key = BuildKey(GetAuthorizedOrgId(), assetId, role);
        var json = JsonSerializer.Serialize(new { role, sdp = payload.Sdp });
        await _cache.SetStringAsync(key, json, new DistributedCacheEntryOptions { AbsoluteExpirationRelativeToNow = SignalTtl });

        _logger.LogDebug("RtcSignal stored in distributed cache: assetId={AssetId} role={Role}", assetId, role);
        return Ok(new { stored = true });
    }

    [HttpDelete("{assetId}")]
    public async Task<IActionResult> Delete(string assetId)
    {
        var orgId = GetAuthorizedOrgId();
        await _cache.RemoveAsync(BuildKey(orgId, assetId, "presenter"));
        await _cache.RemoveAsync(BuildKey(orgId, assetId, "viewer"));
        _logger.LogDebug("RtcSignal cleared from distributed cache: assetId={AssetId}", assetId);
        return Ok(new { cleared = true });
    }

    private string GetAuthorizedOrgId()
    {
        return Request.Headers.TryGetOrganizationId(out var orgId) && !string.IsNullOrWhiteSpace(orgId)
            ? orgId.ToLowerInvariant()
            : "unknown";
    }

    private static string BuildKey(string orgId, string assetId, string role)
        => $"rtc_signal:{orgId}:{assetId.ToLowerInvariant()}:{role}";
}

public class RtcSignalPayload
{
    public string Role { get; set; } = string.Empty;
    public object? Sdp { get; set; }
}
