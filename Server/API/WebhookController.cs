using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Zepwire.Server.Auth;
using Zepwire.Server.Data;
using Zepwire.Server.Extensions;
using Zepwire.Server.Services;
using Zepwire.Shared.Entities;

namespace Zepwire.Server.API;

[ServiceFilter(typeof(ApiAuthorizationFilter))]
[ApiController]
[Route("api/[controller]")]
public class WebhookController : ControllerBase
{
    private readonly AppDb _dbContext;
    private readonly ISecretProtectionService _secretProtection;

    public WebhookController(AppDb dbContext, ISecretProtectionService? secretProtection = null)
    {
        _dbContext = dbContext;
        _secretProtection = secretProtection ?? SecretProtectionService.Fallback;
    }

    private bool IsAuthorizedForOrganization(string orgId)
    {
        return Request.Headers.TryGetOrganizationId(out var authorizedOrgId) &&
               !string.IsNullOrWhiteSpace(authorizedOrgId) &&
               string.Equals(orgId, authorizedOrgId, StringComparison.Ordinal);
    }

    [HttpGet("{orgId}")]
    [RequiresPermission("webhooks")]
    public async Task<IActionResult> GetWebhooks(string orgId)
    {
        if (!IsAuthorizedForOrganization(orgId)) return Forbid();

        var webhooks = await _dbContext.WebhookEndpoints
            .AsNoTracking()
            .Where(x => x.OrganizationID == orgId)
            .ToListAsync();

        foreach (var w in webhooks)
        {
            w.SecretToken = string.IsNullOrWhiteSpace(w.SecretToken) ? null : "********";
        }

        return Ok(webhooks);
    }

    [HttpPost("{orgId}")]
    [RequiresPermission("webhooks")]
    public async Task<IActionResult> CreateWebhook(string orgId, [FromBody] WebhookEndpoint webhook)
    {
        if (!IsAuthorizedForOrganization(orgId)) return Forbid();

        var (isSafeUrl, urlError, _) = await SafeOutboundHttpValidator.ValidateUrlAsync(webhook.Url, requireHttps: false);
        if (!isSafeUrl)
        {
            return BadRequest(urlError ?? "Invalid webhook URL.");
        }

        webhook.OrganizationID = orgId;
        webhook.ID = Guid.NewGuid().ToString();
        if (!string.IsNullOrWhiteSpace(webhook.SecretToken))
        {
            webhook.SecretToken = _secretProtection.Protect(webhook.SecretToken);
        }

        await _dbContext.WebhookEndpoints.AddAsync(webhook);
        await _dbContext.SaveChangesAsync();

        return Ok(new
        {
            webhook.ID,
            webhook.CreatedOn,
            webhook.Url,
            webhook.Name,
            SecretToken = string.IsNullOrWhiteSpace(webhook.SecretToken) ? null : "********",
            webhook.IsEnabled,
            webhook.OrganizationID
        });
    }

    [HttpDelete("{orgId}/{webhookId}")]
    [RequiresPermission("webhooks")]
    public async Task<IActionResult> DeleteWebhook(string orgId, string webhookId)
    {
        if (!IsAuthorizedForOrganization(orgId)) return Forbid();

        var webhook = await _dbContext.WebhookEndpoints
            .FirstOrDefaultAsync(x => x.ID == webhookId && x.OrganizationID == orgId);

        if (webhook == null)
        {
            return NotFound();
        }

        _dbContext.WebhookEndpoints.Remove(webhook);
        await _dbContext.SaveChangesAsync();

        return Ok();
    }
}
