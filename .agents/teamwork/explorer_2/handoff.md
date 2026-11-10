# Handoff Report: Verification of Finding 5 (Multi-Tenant IDOR Across Device Controllers)

**Agent**: Explorer 2 (`teamwork_explorer`)  
**Working Directory**: `/Users/sam/Documents/zepwire/.agents/teamwork/explorer_2`  
**Target**: Finding 5 — Widespread Multi-Tenant IDOR Across Device Management Controllers  
**Verdict**: **CONFIRMED**  

---

## 1. Observation

Direct code inspections across 10 controllers in `Server/API/` plus supporting auth infrastructure revealed the following exact lines and behaviors:

### A. The 10 Target Controllers
1. **`Server/API/SecurityAuditController.cs`**:
   - Class level: `[ServiceFilter(typeof(ApiAuthorizationFilter))]` (Line 18), `[Route("api/[controller]")]` (Line 20).
   - Injected dependencies: `AppDb _dbContext`, `IHubContext<AgentHub, IAgentHubClient>`, `IAgentHubSessionCache`, `IDistributedCache`. Note: `IDataService` is NOT injected.
   - Line 40: `[HttpGet("{deviceId}")]` / `[RequiresPermission("inventory:view")]` calls `_dbContext.DeviceSecurityPostures.FirstOrDefaultAsync(x => x.DeviceID == deviceId)` (Line 44) or `_sessionCache.TryGetConnectionId(deviceId, out var connectionId)` (Line 51). Zero tenant validation.
   - Line 85: `[HttpGet("{deviceId}/recovery-key")]` / `[RequiresPermission("inventory:edit")]` (Note: audit report called it `/bitlocker`; actual route is `/recovery-key`). Queries `_dbContext.DeviceSecurityPostures` or dispatches `GetBitLockerRecoveryKey` to agent (Line 141) via `_sessionCache.TryGetConnectionId`. Zero tenant validation.

2. **`Server/API/FileManagerController.cs`**:
   - Class level: `[Route("api/[controller]")]` (Line 21), `[ServiceFilter(typeof(ApiAuthorizationFilter))]` (Line 23).
   - Helper `TryGetConnectionId(string deviceId, ...)` (Lines 49–69) checks `_sessionCache.TryGetConnectionId(deviceId, out connectionId)` and falls back to matching `DeviceName` or `SerialNumber` across all devices in cache.
   - All 9 actions accept `{deviceId}` with zero tenant check:
     - Line 71: `[HttpGet("{deviceId}")]` (`GetDirectory`)
     - Line 96: `[HttpDelete("{deviceId}")]` (`DeleteItem`)
     - Line 126: `[HttpGet("{deviceId}/download")]` (`DownloadFile`)
     - Line 179: `[HttpPost("{deviceId}/upload")]` (`UploadFile`)
     - Line 215: `[HttpPost("{deviceId}/rename")]` (`RenameItem`)
     - Line 245: `[HttpPost("{deviceId}/move")]` (`MoveItem`)
     - Line 275: `[HttpPost("{deviceId}/copy")]` (`CopyItem`)
     - Line 305: `[HttpPost("{deviceId}/create-directory")]` (`CreateDirectory`)
     - Line 335: `[HttpPost("{deviceId}/create-file")]` (`CreateFile`)

3. **`Server/API/ProcessesController.cs`**:
   - Class level: `[ServiceFilter(typeof(ApiAuthorizationFilter))]` (Line 13).
   - Line 32: `[HttpGet("{deviceId}")]` (`GetProcesses`) — dispatches `GetProcesses` via `_sessionCache.TryGetConnectionId` without tenant check (Lines 36–44).
   - Line 57: `[HttpPost("{deviceId}/kill")]` (`KillProcess`) — dispatches `KillProcess` on agent via `_sessionCache.TryGetConnectionId` without tenant check (Lines 61–69).

4. **`Server/API/ServicesController.cs`**:
   - Class level: `[ServiceFilter(typeof(ApiAuthorizationFilter))]` (Line 13).
   - Line 32: `[HttpGet("{deviceId}")]` (`GetServices`) — calls `GetServices` via `_sessionCache.TryGetConnectionId` without tenant check (Lines 36–44).
   - Line 57: `[HttpPost("{deviceId}/control")]` (`ControlService`) — dispatches `ControlService` (start, stop, restart, setStartupType) via `_sessionCache.TryGetConnectionId` without tenant check (Lines 61–69).

5. **`Server/API/RegistryController.cs`**:
   - Class level: `[ServiceFilter(typeof(ApiAuthorizationFilter))]` (Line 13).
   - All 5 actions query `_sessionCache.TryGetConnectionId(deviceId, ...)` and dispatch directly without tenant check:
     - Line 32: `[HttpGet("{deviceId}")]` (`GetRegistryKey`)
     - Line 57: `[HttpPost("{deviceId}/create-key")]` (`CreateKey`)
     - Line 82: `[HttpPost("{deviceId}/delete-key")]` (`DeleteKey`)
     - Line 107: `[HttpPost("{deviceId}/set-value")]` (`SetValue`)
     - Line 132: `[HttpPost("{deviceId}/delete-value")]` (`DeleteValue`)

6. **`Server/API/ScheduledTasksController.cs`**:
   - Class level: `[ServiceFilter(typeof(ApiAuthorizationFilter))]` (Line 13).
   - All 5 actions query `_sessionCache.TryGetConnectionId(deviceId, ...)` without tenant check:
     - Line 32: `[HttpGet("{deviceId}")]` (`GetScheduledTasks`)
     - Line 57: `[HttpPost("{deviceId}/run")]` (`RunTask`)
     - Line 82: `[HttpPost("{deviceId}/state")]` (`SetTaskState`)
     - Line 107: `[HttpPost("{deviceId}/delete")]` (`DeleteTask`)
     - Line 132: `[HttpPost("{deviceId}/create")]` (`CreateTask`) — dispatches `CreateScheduledTask` with `RunAsSystem = true` (Line 156), allowing arbitrary executable execution as NT AUTHORITY\SYSTEM.

7. **`Server/API/SoftwareController.cs`**:
   - Class level: `[ServiceFilter(typeof(ApiAuthorizationFilter))]` (Line 20).
   - Line 42: `[HttpGet("{deviceId}")]` (`GetSoftware`) — queries `_dbContext.DeviceSoftware.Where(x => x.DeviceID == deviceId)` (Line 47) and dispatches `GetSoftwareList` via `_sessionCache` without tenant check (Lines 66–87).
   - Line 154: `[HttpPost("{deviceId}/uninstall")]` (`UninstallSoftware`) — dispatches `UninstallSoftware` via `_sessionCache.TryGetConnectionId` without tenant check (Lines 158–166).

8. **`Server/API/EventLogsController.cs`**:
   - Class level: `[ServiceFilter(typeof(ApiAuthorizationFilter))]` (Line 13).
   - Line 32: `[HttpGet("{deviceId}")]` (`GetEventLogs`) — dispatches `GetEventLogs` via `_sessionCache.TryGetConnectionId` without tenant check (Lines 41–49).
   - Line 68: `[HttpPost("{deviceId}/clear")]` (`ClearLog`) — dispatches `ClearEventLog` via `_sessionCache.TryGetConnectionId` without tenant check (Lines 72–80).

9. **`Server/API/HardwareHealthController.cs`**:
   - Class level: `[ServiceFilter(typeof(ApiAuthorizationFilter))]` (Line 13).
   - Line 32: `[HttpGet("{deviceId}")]` (`GetHardwareHealth`) — dispatches `GetHardwareHealth` via `_sessionCache.TryGetConnectionId` without tenant check (Lines 36–44).

10. **`Server/API/NetworkDiagController.cs`**:
    - Class level: `[ServiceFilter(typeof(ApiAuthorizationFilter))]` (Line 16).
    - Line 38: `[HttpGet("{deviceId}")]` (`GetNetworkDiagnostics`) — reads from `_dbContext.DeviceNetworkDiagnostics` (Line 42) or live agent via `_sessionCache` (Lines 49–61) without tenant check.
    - Line 83: `[HttpPost("{deviceId}/flush-dns")]` (`FlushDns`) — calls `FlushDnsCache` via `_sessionCache` without tenant check (Lines 87–95).
    - Line 108: `[HttpPost("{deviceId}/ping")]` (`RunPing`) — executes ping from agent via `_sessionCache` without tenant check (Lines 112–121).
    - Line 134: `[HttpPost("{deviceId}/traceroute")]` (`RunTraceroute`) — executes traceroute from agent via `_sessionCache` without tenant check (Lines 138–146).

### B. Filter Infrastructure
- `Server/Auth/ApiAuthorizationFilter.cs#L261-L295`: `MapPathToTab(path)` maps these routes to tab `"inventory"`.
- `Server/Auth/ApiAuthorizationFilter.cs#L124-L131`: Verifies that user role has permission to access `"inventory"`. Line 146 populates `http.Request.Headers["OrganizationID"] = userResult.Value.OrganizationID;`, but the controller actions never inspect this header.
- `Server/Auth/RequiresPermissionAttribute.cs#L51-L60`: Verifies whether user's role contains permission string (e.g. `inventory:view` or `inventory:edit`). No object/tenant scoping exists.

### C. Reference Implementations
- `Server/Services/DataService.cs#L1044-L1063`: `DoesUserHaveAccessToDevice(string deviceId, ZepwireUser zepwireUser)` enforces:
  - `zepwireUser.IsServerAdmin`
  - `device.OrganizationID == zepwireUser.OrganizationID`
  - MSP sub-organization matching (`dbContext.Organizations.Any(o => o.ID == device.OrganizationID && o.ParentOrganizationId == zepwireUser.OrganizationID)`)
  - Device group / inventory permissions.
- `Server/API/ScriptingController.cs#L69-L105`: Calls `_dataService.DoesUserHaveAccessToDevice(deviceID, userResult.Value)` and checks `device.OrganizationID != orgId`.
- `Server/API/DevicesController.cs`: Calls `_dataService.DoesUserHaveAccessToDevice` on lines 97, 142, 212, 246, 288, and 304.
- **Omission in `DevicesController.cs`**: Line 265 (`[HttpPost("{deviceId}/scan")]`) also fails to call `DoesUserHaveAccessToDevice`.

---

## 2. Logic Chain

1. **Step 1 (Observation A + B)**: Any authenticated user with a standard technician or administrator role in their own tenant organization possesses `inventory:view`, `inventory:edit`, and `inventory:delete` permissions for the `"inventory"` tab.
2. **Step 2 (Observation B)**: When such a user sends an HTTP request to any of the 10 device controllers specifying a `deviceId` belonging to a completely different tenant organization, `ApiAuthorizationFilter` and `RequiresPermissionFilter` check only the caller's tab and role permissions. Both filters evaluate to `true` and allow the request to proceed.
3. **Step 3 (Observation A)**: None of the 10 controllers inspect the caller's organization ID or invoke `DoesUserHaveAccessToDevice`. The controller takes `deviceId` from the route and immediately reads database records matching that ID or looks up the live SignalR connection ID in the server-wide `_sessionCache`.
4. **Step 4 (Observation A.2)**: In `FileManagerController`, `TryGetConnectionId` falls back to querying `_sessionCache.GetAllDevices()` for matching `DeviceName` or `SerialNumber`, allowing attackers to access cross-tenant devices without knowing device GUIDs.
5. **Step 5 (Observation A.1, A.6)**: The attacker can exfiltrate BitLocker encryption keys (`SecurityAuditController`) or achieve cross-tenant remote code execution as SYSTEM via `ScheduledTasksController.CreateTask` with `RunAsSystem = true`.
6. **Step 6 (Observation C)**: The platform already contains a robust authorization method (`DataService.DoesUserHaveAccessToDevice`) that correctly handles single-tenant, MSP parent-child hierarchies, and device groups, proving that the omission in these 10 controllers (plus `DevicesController.TriggerScan`) is an unmitigated IDOR vulnerability.

---

## 3. Caveats

1. **Host-Level Server Admins**: If a user has `IsServerAdmin == true`, cross-tenant device management is intended system functionality. The vulnerability specifically affects cross-tenant access between non-server-admin users across distinct tenant organizations.
2. **Device Offline Condition**: SignalR dispatches to offline agents fail with `404 Not Found ("Device not online")`. However, database queries (e.g. BitLocker recovery keys, security posture snapshots, software inventory, network diagnostics) are retrievable even when the victim machine is offline.
3. **Route Discrepancy in Audit Report**: The audit report described the BitLocker endpoint as `GET /api/SecurityAudit/{deviceId}/bitlocker`. The actual route in `SecurityAuditController.cs#L85` is `GET /api/SecurityAudit/{deviceId}/recovery-key`. The underlying finding of unauthenticated cross-tenant access to BitLocker keys is completely confirmed.

---

## 4. Conclusion

Finding 5 is **CONFIRMED** as a High-severity (CVSS 8.5) vulnerability across all 10 controllers. 

The application fails to enforce object-level and tenant-level access control on device management routes. Any authenticated user with basic inventory permissions can perform arbitrary operations—ranging from BitLocker key extraction to full arbitrary file system tampering and NT AUTHORITY\SYSTEM remote code execution—against any online device belonging to any tenant on the server.

Remediation requires implementing a centralized `ValidateDeviceAccess` action filter that intercepts `deviceId` / `id` parameters, calls `_dataService.DoesUserHaveAccessToDevice` for session callers, validates `OrganizationID` header matching for API token callers, and returns `404 Not Found` or `403 Forbidden` if validation fails.

---

## 5. Verification Method

To independently verify these findings:
1. Inspect the 10 controller files and lines documented in Section 1. Note the absence of `DoesUserHaveAccessToDevice` and the direct queries to `_dbContext` and `_sessionCache`.
2. Inspect `Server/Auth/ApiAuthorizationFilter.cs#L36-L149` to verify that it only checks tab permissions and sets headers without validating route parameters.
3. Inspect `Server/Auth/RequiresPermissionAttribute.cs#L33-L62` to verify that it only checks role permissions.
4. Compare with `Server/API/ScriptingController.cs#L69-L105` and `Server/Services/DataService.cs#L1044-L1063` to observe the intended tenant verification mechanism.
5. Invalidation Condition: Finding 5 would be invalidated if an action filter, global middleware, or database-level row-security mechanism intercepted requests to these 10 controllers and verified that the target device's `OrganizationID` matches the caller's `OrganizationID`. Codebase inspection confirms no such mechanism exists.
