# Role-Based Access Control (RBAC)

Zepwire implements a multi-tiered Role-Based Access Control (RBAC) system designed for Managed Service Providers (MSPs) and internal IT departments. The RBAC model ensures that technicians and administrators only have access to the resources and endpoints they are explicitly authorized to manage.

## Identity Hierarchy

1. **Server Tenants**: Zepwire supports multi-tenancy. A single Server instance can host multiple logical "Tenants" or "Organizations".
2. **Organizations**: Logical groupings of users, device groups, and assets. Data is strictly isolated between organizations.
3. **Users (Team Members)**: Individuals logging into the web dashboard, typically IT staff or technicians.
4. **Device Groups**: Endpoints (Agents) are assigned to groups. Users are then granted permissions against these groups.

## Tenant Resolution & Isolation

Tenant scope is enforced at the data layer, not just in controllers:

- `TenantContextMiddleware` runs after authentication and resolves the caller's organization via `TenantResolver` (backed by `IDataService.GetUserByName` with NFKC + invariant normalization). Authenticated users whose tenant cannot be resolved fail closed with 403.
- EF Core query filters on 22 entities apply the ambient tenant automatically; unauthenticated/device paths remain unrestricted by design.
- **Server/root admins** (`IsServerAdmin` / `IsRootServerAdmin`) are unrestricted across organizations.
- **Organization admins** are scoped to their home organization, or to a direct child organization when a valid `X-OrganizationId` header targets one (validated against the org hierarchy, mirroring `ApiAuthorizationFilter`).
- **SignalR**: `ViewerHub` (technician-facing, cookie-authenticated) resolves the tenant at connect, caches it in `Context.Items`, and re-applies scope per invocation — hubs are transient per call, so the scope is set synchronously in the caller flow. Unresolvable users are aborted at connect. `DesktopHub`/`AgentHub` are device-token authenticated and intentionally tenant-unscoped; tenancy there is enforced per-device.

## Core Roles and Policies

Access in Zepwire is evaluated dynamically using ASP.NET Core `IAuthorizationHandler` implementations.

### 1. Server Admin (`ServerAdminRequirementHandler`)
- Has global access to the entire Zepwire instance.
- Can create, suspend, or delete Organizations/Tenants.
- Can configure global server settings, configure reverse proxies, and review server logs.
- Can manage Server Admins.
- Can manually confirm a user's email (`POST /api/Login/AdminConfirmEmail`).

### 2. Organization Admin (`OrganizationAdminRequirementHandler`)
- Has full access within their specific Organization (or a validated child org).
- Cannot see or interact with data in other Organizations.
- Can invite or remove Team Members within their Org.
- Can create and modify Device Groups.
- Can configure Organization-level branding and self-service portals.

### 3. Standard User / Technician
- Access is restricted based on explicit assignments.
- Technicians must be granted access to specific **Device Groups**. If a technician is not assigned to a Device Group, they cannot see or connect to the devices within that group.
- Can be restricted from executing arbitrary scripts, transferring files, or running remote control sessions (View-only vs. Full Control).

## Fine-Grained Permissions

In addition to roles, Zepwire supports feature-level toggles for users:
- **Remote Control**: Can initiate a WebRTC screen-sharing session.
- **Scripting**: Allowed to create, edit, and execute scripts (`ScriptingController`).
- **File Manager**: Allowed to browse and transfer files remotely (`FileManagerController`).
- **Terminal Access**: Allowed to open a remote interactive terminal.
- **Event Logs & Registry**: Allowed to read/write remote registry keys or view event logs.

## Enforcement

RBAC is enforced at the API Controller level. Endpoints are decorated with `[Authorize]` attributes specifying required policies. The Web UI (React) adapts dynamically, hiding tabs (like Organization Settings, Server Config) based on the claims provided in the user's session context. Data-layer tenant filters provide a second, independent enforcement layer beneath the controllers.
