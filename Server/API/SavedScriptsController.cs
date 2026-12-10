using Microsoft.AspNetCore.Mvc;
using Zepwire.Server.Auth;
using Zepwire.Server.Extensions;
using Zepwire.Server.Services;
using Zepwire.Shared.Entities;

namespace Zepwire.Server.API;

[Route("api/[controller]")]
[ApiController]
public class SavedScriptsController : ControllerBase
{
    private readonly IDataService _dataService;

    public SavedScriptsController(IDataService dataService)
    {
        _dataService = dataService;
    }

    [ServiceFilter(typeof(ExpiringTokenFilter))]
    [HttpGet("{scriptId}")]
    public async Task<ActionResult<SavedScript>> GetScript(Guid scriptId)
    {
        if (HttpContext.Items.TryGetValue("ExpiringTokenContext", out var ctxObj) &&
            ctxObj is ExpiringTokenContext tokenCtx)
        {
            if (tokenCtx.SavedScriptId.HasValue && tokenCtx.SavedScriptId.Value != scriptId)
            {
                return Forbid();
            }
        }

        var result = await _dataService.GetSavedScript(scriptId);
        if (!result.IsSuccess || result.Value == null)
        {
            return NotFound();
        }

        if (!Request.Headers.TryGetOrganizationId(out var orgId) ||
            string.IsNullOrWhiteSpace(orgId) ||
            !string.Equals(result.Value.OrganizationID, orgId, StringComparison.OrdinalIgnoreCase))
        {
            return Unauthorized();
        }

        return result.Value;
    }
}
