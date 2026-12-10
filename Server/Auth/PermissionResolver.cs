using Zepwire.Server.Models;
using Zepwire.Shared.Entities;

namespace Zepwire.Server.Auth;

/// <summary>
/// Backend mirror of the frontend resolvePermissions() logic in
/// Zepwire.Web/src/lib/permissions.ts. Expands legacy tab IDs into their
/// granular sub-permissions so backend [RequiresPermission] checks agree
/// with what the portal shows for a given role.
/// </summary>
public static class PermissionResolver
{
    private static readonly HashSet<string> OrganizationAdminRoles = new(StringComparer.OrdinalIgnoreCase)
    {
        "Server Administrator",
        "System Administrator",
        "MSP Administrator",
        "IT Administrator",
        "Tenant Administrator"
    };

    public static bool IsOrganizationAdmin(ZepwireUser? user)
    {
        if (user is null) return false;
        if (user.IsServerAdmin || user.IsRootServerAdmin || user.IsAdministrator) return true;
        var role = user.UserOptions?.Role?.Trim();
        return !string.IsNullOrEmpty(role) && OrganizationAdminRoles.Contains(role);
    }

    public static string ResolveEffectiveRole(ZepwireUser? user)
    {
        if (user is null) return "Support Technician";
        if (user.IsServerAdmin || user.IsRootServerAdmin) return "Server Administrator";
        var explicitRole = user.UserOptions?.Role?.Trim();
        if (!string.IsNullOrEmpty(explicitRole) &&
            (!user.IsAdministrator || !explicitRole.Equals("Support Technician", StringComparison.OrdinalIgnoreCase)))
        {
            return explicitRole;
        }
        if (user.IsAdministrator) return "MSP Administrator";
        return "Support Technician";
    }

    private static readonly Dictionary<string, string[]> LegacyTabMap = new()
    {
        { "inventory", new[]
            {
                "inventory:view", "inventory:edit", "inventory:delete",
                "inventory:export", "inventory:import",
                "inventory:remote-control", "inventory:wake", "inventory:uninstall-agent"
            }
        },
        { "groups", new[]
            {
                "groups:view", "groups:create", "groups:delete",
                "groups:assign", "groups:bulk-assign", "groups:remove-device"
            }
        },
        { "scripts", new[]
            {
                "scripts:view", "scripts:run", "scripts:create",
                "scripts:delete", "scripts:schedule"
            }
        },
        { "remote-control", new[]
            {
                "remote-control:view", "remote-control:connect",
                "remote-control:file-transfer", "remote-control:terminal"
            }
        },
        { "user-management", new[]
            {
                "users:view", "users:invite", "users:delete", "users:change-role"
            }
        },
        { "api-keys", new[]
            {
                "api-keys:view", "api-keys:create", "api-keys:delete"
            }
        },
        { "audit-logs", new[]
            {
                "audit-logs:view", "audit-logs:export"
            }
        },
        { "patching", new[]
            {
                "patching:view", "patching:approve"
            }
        },
        { "remediation", new[]
            {
                "remediation:view", "remediation:edit", "remediation:delete"
            }
        }
    };

    public static HashSet<string> ResolvePermissions(string role, bool isServerAdmin, RolePermissionConfig config)
    {
        var normalizedRole = (role ?? "").Trim();
        var isSuper = isServerAdmin ||
                      normalizedRole.Equals("Server Administrator", StringComparison.OrdinalIgnoreCase) ||
                      normalizedRole.Equals("System Administrator", StringComparison.OrdinalIgnoreCase) ||
                      normalizedRole.Equals("MSP Administrator", StringComparison.OrdinalIgnoreCase);

        if (isSuper)
        {
            var all = new HashSet<string>();
            foreach (var list in LegacyTabMap.Values)
            {
                all.UnionWith(list);
            }
            all.Add("users:manage-permissions");
            all.Add("server-config");
            all.Add("server-logs");
            all.Add("server-tenants");
            all.Add("organization");
            all.Add("branding");
            all.Add("webhooks");
            all.Add("deploy");
            all.Add("downloads");
            all.Add("self-service-apps");
            all.Add("personal-data");
            return all;
        }

        var result = new HashSet<string>();

        var raw = LookupPermissions(normalizedRole, config);
        if (raw is null)
        {
            var defaults = new RolePermissionConfig();
            raw = LookupPermissions(normalizedRole, defaults)
                 ?? (normalizedRole.IndexOf("Admin", StringComparison.OrdinalIgnoreCase) >= 0
                     ? defaults.Permissions["MSP Administrator"]
                     : defaults.Permissions["Support Technician"]);
        }

        foreach (var item in raw)
        {
            if (LegacyTabMap.TryGetValue(item, out var expanded))
            {
                result.UnionWith(expanded);
            }
            else
            {
                result.Add(item);
            }
        }

        if (normalizedRole.Equals("IT Administrator", StringComparison.OrdinalIgnoreCase) ||
            normalizedRole.Equals("Tenant Administrator", StringComparison.OrdinalIgnoreCase))
        {
            result.Add("users:manage-permissions");
        }

        result.Remove("server-config");
        result.Remove("server-logs");
        result.Remove("server-tenants");

        return result;
    }

    private static List<string>? LookupPermissions(string role, RolePermissionConfig config)
    {
        if (config.Permissions is null)
        {
            return null;
        }

        if (config.Permissions.TryGetValue(role, out var raw) && raw is not null)
        {
            return raw;
        }

        var matchingKey = config.Permissions.Keys.FirstOrDefault(k =>
            k.Equals(role, StringComparison.OrdinalIgnoreCase));
        if (matchingKey is not null && config.Permissions.TryGetValue(matchingKey, out raw) && raw is not null)
        {
            return raw;
        }

        return null;
    }
}
