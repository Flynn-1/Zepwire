using Zepwire.Shared.Enums;
using System.ComponentModel.DataAnnotations;

namespace Zepwire.Shared.Models;

public class ZepwireUserOptions
{
    [Display(Name = "Display Name")]
    [StringLength(100)]
    public string? DisplayName { get; set; }

    [Display(Name = "First Name")]
    [StringLength(100)]
    public string? FirstName { get; set; }

    [Display(Name = "Last Name")]
    [StringLength(100)]
    public string? LastName { get; set; }

    [Display(Name = "PS Core Shortcut")]
    [StringLength(10)]
    public string CommandModeShortcutPSCore { get; set; } = "/pscore";
    [Display(Name = "Windows PS Shortcut")]
    [StringLength(10)]
    public string CommandModeShortcutWinPS { get; set; } = "/winps";
    [Display(Name = "CMD Shortcut")]
    [StringLength(10)]
    public string CommandModeShortcutCMD { get; set; } = "/cmd";
    [Display(Name = "Bash Shortcut")]
    [StringLength(10)]
    public string CommandModeShortcutBash { get; set; } = "/bash";

    [Display(Name = "Theme")]
    public Theme Theme { get; set; }

    [Display(Name = "Portal Theme ID")]
    [StringLength(64)]
    public string? ThemeId { get; set; }

    [Display(Name = "Role")]
    [StringLength(100)]
    public string Role { get; set; } = "Support Technician";
}
