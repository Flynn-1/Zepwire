namespace Zepwire.Shared.Entities;

public class BrandingConfig
{
    public string OrgId { get; set; } = "default";
    
    // Hex colors, e.g. "#FF5733"
    public string PrimaryColor { get; set; } = "#3498db";
    public string SecondaryColor { get; set; } = "#2ecc71";
    
    // Base64 encoded images or URLs
    public string? LogoBase64 { get; set; }
    
    // Custom SVG path data for tray icons, etc.
    public string? CustomTrayIconSvg { get; set; }
    
    public string AppName { get; set; } = "Zepwire Agent";
}
