namespace Zepwire.Shared.Enums;

/// <summary>
/// Defines the permission scope for an API token.
/// Scopes are additive flags — combine with bitwise OR to grant multiple permissions.
/// </summary>
[Flags]
public enum ApiTokenScope
{
    /// <summary>No permissions — token cannot do anything.</summary>
    None = 0,

    /// <summary>Read-only access to device inventory and telemetry.</summary>
    DevicesRead = 1 << 0,

    /// <summary>Write access to device settings (e.g., notes, groups).</summary>
    DevicesWrite = 1 << 1,

    /// <summary>Read-only access to saved scripts and results.</summary>
    ScriptsRead = 1 << 2,

    /// <summary>Execute scripts on devices.</summary>
    ScriptsExecute = 1 << 3,

    /// <summary>Read-only access to alert rules and history.</summary>
    AlertsRead = 1 << 4,

    /// <summary>Create and modify alert rules.</summary>
    AlertsWrite = 1 << 5,

    /// <summary>Read-only access to organization and user metadata.</summary>
    OrganizationRead = 1 << 6,

    /// <summary>Modify organization settings and users.</summary>
    OrganizationWrite = 1 << 7,

    /// <summary>
    /// Full access — equivalent to all scopes combined.
    /// Backwards-compatible default for existing tokens that pre-date scoped keys.
    /// </summary>
    FullAccess = ~0
}
