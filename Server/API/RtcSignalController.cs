using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Caching.Distributed;
using Zepwire.Server.Auth;
using System.Text.Json;

using Microsoft.AspNetCore.RateLimiting;

namespace Zepwire.Server.API;

/// <summary>
/// Distributed WebRTC SDP offer/answer relay for screen share signaling.
/// Stores SDP payloads in distributed cache (Redis) for cross-node multi-instance support.
/// </summary>
[ApiController]
[Route("api/[controller]")]
[EnableRateLimiting(RateLimiting.PolicyNames.RtcSignal)]
[ServiceFilter(typeof(ApiAuthorizationFilter))]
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

    /// <summary>
    /// GET /api/RtcSignal/{assetId}
    /// Returns the most recent SDP signal stored for this assetId (any role).
    /// </summary>
    [HttpGet("{assetId}")]
    public async Task<IActionResult> Get(string assetId)
    {
        var presenterKey = BuildKey(assetId, "presenter");
        var viewerKey    = BuildKey(assetId, "viewer");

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

        return Ok(new { });   // empty — no signal yet, caller retries
    }

    /// <summary>
    /// GET /api/RtcSignal/{assetId}/{role}
    /// Returns the SDP signal for a specific role (presenter | viewer).
    /// </summary>
    [HttpGet("{assetId}/{role}")]
    public async Task<IActionResult> GetByRole(string assetId, string role)
    {
        var key = BuildKey(assetId, role.ToLowerInvariant());
        var signal = await _cache.GetStringAsync(key);
        if (!string.IsNullOrEmpty(signal))
        {
            return Content(signal, "application/json");
        }
        return Ok(new { });
    }

    /// <summary>
    /// POST /api/RtcSignal/{assetId}
    /// Stores an SDP offer or answer. Body must contain { role: "presenter"|"viewer", sdp: ... }
    /// </summary>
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

        var key = BuildKey(assetId, role);
        var json = JsonSerializer.Serialize(new { role, sdp = payload.Sdp });
        await _cache.SetStringAsync(key, json, new DistributedCacheEntryOptions { AbsoluteExpirationRelativeToNow = SignalTtl });

        _logger.LogDebug("RtcSignal stored in distributed cache: assetId={AssetId} role={Role}", assetId, role);
        return Ok(new { stored = true });
    }

    /// <summary>
    /// DELETE /api/RtcSignal/{assetId}
    /// Clears both presenter and viewer signals for this assetId (called on session end).
    /// </summary>
    [HttpDelete("{assetId}")]
    public async Task<IActionResult> Delete(string assetId)
    {
        await _cache.RemoveAsync(BuildKey(assetId, "presenter"));
        await _cache.RemoveAsync(BuildKey(assetId, "viewer"));
        _logger.LogDebug("RtcSignal cleared from distributed cache: assetId={AssetId}", assetId);
        return Ok(new { cleared = true });
    }

    private static string BuildKey(string assetId, string role)
        => $"rtc_signal:{assetId.ToLowerInvariant()}:{role}";
}

public class RtcSignalPayload
{
    public string Role { get; set; } = string.Empty;
    public object? Sdp  { get; set; }
}
