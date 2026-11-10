using Microsoft.AspNetCore.Mvc;
using Zepwire.Server.Auth;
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
        var result =  await _dataService.GetSavedScript(scriptId);
        if (!result.IsSuccess || result.Value == null)
        {
            return NotFound();
        }

        if (Request.Headers.TryGetValue("OrganizationID", out var orgHeader) &&
            !string.IsNullOrWhiteSpace(orgHeader.ToString()) &&
            !string.Equals(result.Value.OrganizationID, orgHeader.ToString(), StringComparison.OrdinalIgnoreCase))
        {
            return Unauthorized();
        }

        return result.Value;
    }
}
