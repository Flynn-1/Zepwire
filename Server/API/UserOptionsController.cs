using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Identity;
using Zepwire.Server.Data;
using Zepwire.Shared.Entities;
using Zepwire.Shared.Models;
using Zepwire.Server.Auth;

namespace Zepwire.Server.API;

[Route("api/[controller]")]
[ApiController]
public class UserOptionsController : ControllerBase
{
    private readonly IAppDbFactory _appDbFactory;
    private readonly UserManager<ZepwireUser> _userManager;

    public UserOptionsController(IAppDbFactory appDbFactory, UserManager<ZepwireUser> userManager)
    {
        _appDbFactory = appDbFactory;
        _userManager = userManager;
    }

    private static readonly HashSet<string> AllowedThemeIds = new(StringComparer.OrdinalIgnoreCase)
    {
        "light", "dark", "paper", "carbon", "terminal", "lights-out",
        "sunrise", "eclipse", "cloud", "charcoal", "obsidian", "neon"
    };

    public class UserOptionsDto
    {
        public string? DisplayName { get; set; }
        public string? PhoneNumber { get; set; }
        public bool PhoneNumberConfirmed { get; set; }
        public string? CommandModeShortcutPSCore { get; set; }
        public string? CommandModeShortcutWinPS { get; set; }
        public string? CommandModeShortcutCMD { get; set; }
        public string? CommandModeShortcutBash { get; set; }
        public string? ThemeId { get; set; }
    }

    [HttpGet]
    [ServiceFilter(typeof(ApiAuthorizationFilter))]
    public async Task<IActionResult> Get()
    {
        if (User?.Identity?.IsAuthenticated != true || string.IsNullOrWhiteSpace(User.Identity.Name))
        {
            return Unauthorized();
        }

        var user = await _userManager.FindByNameAsync(User.Identity.Name);
        if (user == null)
        {
            return NotFound();
        }

        var opts = user.UserOptions ?? new ZepwireUserOptions();
        return Ok(new UserOptionsDto
        {
            DisplayName = opts.DisplayName ?? user.Email,
            PhoneNumber = user.PhoneNumber,
            PhoneNumberConfirmed = user.PhoneNumberConfirmed,
            CommandModeShortcutPSCore = opts.CommandModeShortcutPSCore ?? "/Core",
            CommandModeShortcutWinPS = opts.CommandModeShortcutWinPS ?? "/winps",
            CommandModeShortcutCMD = opts.CommandModeShortcutCMD ?? "/cmd",
            CommandModeShortcutBash = opts.CommandModeShortcutBash ?? "/bash",
            ThemeId = opts.ThemeId
        });
    }

    [HttpPost]
    [ServiceFilter(typeof(ApiAuthorizationFilter))]
    public async Task<IActionResult> Post([FromBody] UserOptionsDto dto)
    {
        if (User?.Identity?.IsAuthenticated != true || string.IsNullOrWhiteSpace(User.Identity.Name))
        {
            return Unauthorized();
        }

        using var dbContext = _appDbFactory.GetContext();
        var user = dbContext.Users.FirstOrDefault(u => u.UserName == User.Identity.Name);
        if (user == null)
        {
            return NotFound();
        }

        if (user.UserOptions == null)
        {
            user.UserOptions = new ZepwireUserOptions();
        }

        if (dto.DisplayName != null) user.UserOptions.DisplayName = dto.DisplayName;
        if (dto.PhoneNumber != null)
        {
            user.PhoneNumber = string.IsNullOrWhiteSpace(dto.PhoneNumber) ? null : dto.PhoneNumber.Trim();
            user.PhoneNumberConfirmed = !string.IsNullOrWhiteSpace(user.PhoneNumber);
        }
        if (!string.IsNullOrWhiteSpace(dto.CommandModeShortcutPSCore)) user.UserOptions.CommandModeShortcutPSCore = dto.CommandModeShortcutPSCore;
        if (!string.IsNullOrWhiteSpace(dto.CommandModeShortcutWinPS)) user.UserOptions.CommandModeShortcutWinPS = dto.CommandModeShortcutWinPS;
        if (!string.IsNullOrWhiteSpace(dto.CommandModeShortcutCMD)) user.UserOptions.CommandModeShortcutCMD = dto.CommandModeShortcutCMD;
        if (!string.IsNullOrWhiteSpace(dto.CommandModeShortcutBash)) user.UserOptions.CommandModeShortcutBash = dto.CommandModeShortcutBash;
        if (!string.IsNullOrWhiteSpace(dto.ThemeId))
        {
            var normalizedTheme = dto.ThemeId.Trim().ToLowerInvariant();
            if (!AllowedThemeIds.Contains(normalizedTheme))
            {
                return BadRequest($"Unsupported theme ID: {dto.ThemeId}");
            }
            user.UserOptions.ThemeId = normalizedTheme;
        }

        await dbContext.SaveChangesAsync();
        return Ok(new { success = true, themeId = user.UserOptions.ThemeId });
    }
}
