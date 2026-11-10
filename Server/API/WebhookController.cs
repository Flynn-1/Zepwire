using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Zepwire.Server.Data;
using Zepwire.Server.Auth;
using Zepwire.Shared.Entities;

namespace Zepwire.Server.API;

[ServiceFilter(typeof(ApiAuthorizationFilter))]
[ApiController]
[Route("api/[controller]")]
public class WebhookController : ControllerBase
{
    private readonly AppDb _dbContext;

    public WebhookController(AppDb dbContext)
    {
        _dbContext = dbContext;
    }

    [HttpGet("{orgId}")]
    [RequiresPermission("webhooks")]
    public async Task<IActionResult> GetWebhooks(string orgId)
    {
        var webhooks = await _dbContext.WebhookEndpoints
            .Where(x => x.OrganizationID == orgId)
            .ToListAsync();
        return Ok(webhooks);
    }

    [HttpPost("{orgId}")]
    [RequiresPermission("webhooks")]
    public async Task<IActionResult> CreateWebhook(string orgId, [FromBody] WebhookEndpoint webhook)
    {
        webhook.OrganizationID = orgId;
        webhook.ID = Guid.NewGuid().ToString();
        
        await _dbContext.WebhookEndpoints.AddAsync(webhook);
        await _dbContext.SaveChangesAsync();

        return Ok(webhook);
    }

    [HttpDelete("{orgId}/{webhookId}")]
    [RequiresPermission("webhooks")]
    public async Task<IActionResult> DeleteWebhook(string orgId, string webhookId)
    {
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
