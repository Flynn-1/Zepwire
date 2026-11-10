using System;
using System.Collections.Generic;

namespace Zepwire.Server.Models;

public class RolePermissionConfig
{
    public static Guid DbKey { get; } = Guid.Parse("f62e84d9-d0b8-47e2-a720-3b0a7dbf2c14");

    public List<string> Roles { get; set; } = new()
    {
        "MSP Administrator",
        "IT Administrator",
        "Support Technician",
        "System Administrator",
        "Network Engineer",
        "IT Security Specialist"
    };

    public Dictionary<string, List<string>> Permissions { get; set; } = new()
    {
        { "MSP Administrator", new() {
            "inventory:view", "inventory:edit", "inventory:delete", "inventory:export", "inventory:import", "inventory:remote-control", "inventory:wake", "inventory:uninstall-agent",
            "groups:view", "groups:create", "groups:delete", "groups:assign", "groups:bulk-assign", "groups:remove-device",
            "scripts:view", "scripts:run", "scripts:create", "scripts:delete", "scripts:schedule",
            "remote-control:view", "remote-control:connect", "remote-control:file-transfer", "remote-control:terminal",
            "users:view", "users:invite", "users:delete", "users:change-role", "users:manage-permissions",
            "api-keys:view", "api-keys:create", "api-keys:delete",
            "audit-logs:view", "audit-logs:export",
            "patching:view", "patching:approve",
            "remediation:view", "remediation:edit", "remediation:delete",
            "deploy", "downloads", "organization", "branding", "webhooks", "self-service-apps"
        } },
        { "IT Administrator", new() {
            "inventory:view", "inventory:edit", "inventory:delete", "inventory:export", "inventory:import", "inventory:remote-control", "inventory:wake", "inventory:uninstall-agent",
            "groups:view", "groups:create", "groups:delete", "groups:assign", "groups:bulk-assign", "groups:remove-device",
            "scripts:view", "scripts:run", "scripts:create", "scripts:delete", "scripts:schedule",
            "remote-control:view", "remote-control:connect", "remote-control:file-transfer", "remote-control:terminal",
            "users:view", "users:invite", "users:delete", "users:change-role", "users:manage-permissions",
            "api-keys:view", "api-keys:create", "api-keys:delete",
            "audit-logs:view", "audit-logs:export",
            "patching:view", "patching:approve",
            "remediation:view", "remediation:edit", "remediation:delete",
            "deploy", "downloads", "organization", "branding", "webhooks", "self-service-apps"
        } },
        { "Support Technician", new() {
            "inventory:view", "groups:view", "remote-control:view", "remote-control:connect", "audit-logs:view", "downloads"
        } },
        { "System Administrator", new() {
            "inventory:view", "inventory:edit", "inventory:delete", "inventory:export", "inventory:import", "inventory:remote-control", "inventory:wake", "inventory:uninstall-agent",
            "groups:view", "groups:create", "groups:delete", "groups:assign", "groups:bulk-assign", "groups:remove-device",
            "scripts:view", "scripts:run", "scripts:create", "scripts:delete", "scripts:schedule",
            "remote-control:view", "remote-control:connect", "remote-control:file-transfer", "remote-control:terminal",
            "users:view", "users:invite", "users:delete", "users:change-role", "users:manage-permissions",
            "api-keys:view", "api-keys:create", "api-keys:delete",
            "audit-logs:view", "audit-logs:export",
            "patching:view", "patching:approve",
            "remediation:view", "remediation:edit", "remediation:delete",
            "deploy", "downloads", "organization", "branding", "webhooks", "self-service-apps"
        } },
        { "Server Administrator", new() {
            "inventory:view", "inventory:edit", "inventory:delete", "inventory:export", "inventory:import", "inventory:remote-control", "inventory:wake", "inventory:uninstall-agent",
            "groups:view", "groups:create", "groups:delete", "groups:assign", "groups:bulk-assign", "groups:remove-device",
            "scripts:view", "scripts:run", "scripts:create", "scripts:delete", "scripts:schedule",
            "remote-control:view", "remote-control:connect", "remote-control:file-transfer", "remote-control:terminal",
            "users:view", "users:invite", "users:delete", "users:change-role", "users:manage-permissions",
            "api-keys:view", "api-keys:create", "api-keys:delete",
            "audit-logs:view", "audit-logs:export",
            "patching:view", "patching:approve",
            "remediation:view", "remediation:edit", "remediation:delete",
            "deploy", "downloads", "organization", "branding", "webhooks", "self-service-apps"
        } },
        { "Network Engineer", new() {
            "inventory:view", "inventory:edit",
            "groups:view", "groups:create", "groups:assign", "groups:bulk-assign", "groups:remove-device",
            "scripts:view", "scripts:run",
            "remote-control:view", "remote-control:connect", "remote-control:terminal",
            "patching:view"
        } },
        { "IT Security Specialist", new() {
            "inventory:view", "groups:view", "users:view",
            "audit-logs:view", "audit-logs:export",
            "remediation:view", "remediation:edit",
            "patching:view", "patching:approve"
        } }
    };
}
