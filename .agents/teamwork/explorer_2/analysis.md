# Empirical Verification Report: Finding 5 — Widespread Multi-Tenant IDOR Across Device Management Controllers

**Document ID**: VERIFY-FINDING-05  
**Investigator**: Explorer 2 (`teamwork_explorer`)  
**Target Codebase**: Zepwire Server (`Server/API/`)  
**Audit Finding Evaluated**: Finding 5 ("Widespread Multi-Tenant IDOR Across Device Management Controllers", High / CVSS 8.5, CWE-639)  
**Verification Verdict**: **CONFIRMED (with Architectural Refinements and Route Clarifications)**  

---

## 1. Executive Summary

A comprehensive, line-by-line empirical investigation of the Zepwire server codebase was conducted to independently evaluate **Finding 5** from the Security Audit Report. 

Ten device-management API controllers in `Server/API/` were examined:
1. `Server/API/SecurityAuditController.cs`
2. `Server/API/FileManagerController.cs`
3. `Server/API/ProcessesController.cs`
4. `Server/API/ServicesController.cs`
5. `Server/API/RegistryController.cs`
6. `Server/API/ScheduledTasksController.cs`
7. `Server/API/SoftwareController.cs`
8. `Server/API/EventLogsController.cs`
9. `Server/API/HardwareHealthController.cs`
10. `Server/API/NetworkDiagController.cs`

### Key Findings
1. **Verification Status**: **CONFIRMED**. Across all 10 controllers, every single endpoint accepting a `deviceId` route parameter directly executes database queries against `deviceId` or queries `_sessionCache.TryGetConnectionId(deviceId, out var connectionId)` to dispatch commands over SignalR to the agent **without verifying that the device belongs to the authenticated caller's tenant organization or that the caller has access to the device**.
2. **Failure Mode**: The application relies on two filter layers (`ApiAuthorizationFilter` and `RequiresPermissionFilter`), but **both filters operate purely at the functional/tab RBAC level** (e.g. verifying that the caller's role has `inventory:view` or `inventory:edit`). Neither filter inspects route parameters or performs object-level / tenant-level authorization checks.
3. **Severe Impact Scenarios Confirmed**:
   - **BitLocker Key Theft**: `SecurityAuditController` allows any operator with `inventory:edit` in any tenant to exfiltrate BitLocker full-disk encryption recovery keys for any device across all tenants.
   - **Cross-Tenant Remote Code Execution (RCE)**: `ScheduledTasksController.CreateTask` allows any operator with `inventory:edit` to create scheduled tasks running with `RunAsSystem = true` on any online machine in any foreign organization.
   - **Full Arbitrary File System Control**: `FileManagerController` allows reading, downloading, uploading, deleting, and renaming files on endpoints across tenants. Furthermore, `FileManagerController` resolves devices not only by `deviceId` (GUID) but also by `DeviceName` (hostname) or `SerialNumber`, enabling cross-tenant targeting even without knowing device GUIDs.
   - **Service & Process Sabotage**: `ServicesController` and `ProcessesController` allow stopping/killing critical services (e.g., EDR, AV, database) and processes across tenants.
   - **Registry & Event Log Tampering**: `RegistryController` permits arbitrary key/value manipulation across hives, and `EventLogsController` allows reading and clearing forensic event logs.
4. **Reference Precedent Exists**: Strong multi-tenant authorization logic already exists in the codebase in `Server/Services/DataService.cs` (`DoesUserHaveAccessToDevice`), `Server/API/ScriptingController.cs`, and `Server/API/DevicesController.cs`, proving that the omission across these 10 controllers was an oversight rather than an architectural limitation.
5. **Additional Discovery**: An identical IDOR was discovered in `Server/API/DevicesController.cs#L265` (`[HttpPost("{deviceId}/scan")]`), which also omits `DoesUserHaveAccessToDevice` despite the other endpoints in `DevicesController` implementing it.

---

## 2. Root Cause & Architectural Mechanics

### 2.1 The Two Authorization Layers in Play
All 10 target controllers are decorated with:
```csharp
[ServiceFilter(typeof(ApiAuthorizationFilter))]
[ApiController]
[Route("api/[controller]")]
public class <Target>Controller : ControllerBase
```
And individual actions are decorated with:
```csharp
[RequiresPermission("inventory:view")]  // or "inventory:edit", "inventory:delete"
```

Let us trace what each layer does and why neither stops cross-tenant IDOR:

#### A. `ApiAuthorizationFilter` (`Server/Auth/ApiAuthorizationFilter.cs`)
- Defined at `Server/Auth/ApiAuthorizationFilter.cs#L10-L337`.
- **Purpose**: Maps URL routes to high-level functional navigation tabs (e.g. `MapPathToTab(path)` maps `/api/securityaudit`, `/api/filemanager`, `/api/services`, etc. to `"inventory"`).
- **Operation**:
  - Checks if user is authenticated (`http.User.Identity?.IsAuthenticated == true`).
  - For non-server-admin users, resolves role permissions via `PermissionResolver.ResolvePermissions(role, isServerAdmin: false, config)` (lines 124-131).
  - Verifies if the role has permission for `"inventory"` or `"inventory:*"`.
  - Sets `http.Request.Headers["OrganizationID"] = userResult.Value.OrganizationID;` (line 146).
- **Why it fails to prevent IDOR**:
  `ApiAuthorizationFilter` evaluates only `http.Request.Path` to find the tab category ("inventory"). An operator in Tenant A who holds the standard role "Support Technician" or "Administrator" has valid access to the "inventory" tab for their own organization. The filter succeeds and passes the request through. The filter **never inspects the `{deviceId}` parameter or compares the target device's organization with `userResult.Value.OrganizationID`**.

#### B. `RequiresPermissionFilter` (`Server/Auth/RequiresPermissionAttribute.cs`)
- Defined at `Server/Auth/RequiresPermissionAttribute.cs#L17-L90`.
- **Purpose**: Verifies that the caller's role contains a specific permission grant (e.g. `inventory:view`, `inventory:edit`, or `inventory:delete`).
- **Operation**:
  ```csharp
  var resolvedPermissions = PermissionResolver.ResolvePermissions(role, isServerAdmin: false, config);
  if (resolvedPermissions.Contains(_permissionId))
  {
      return; // Authorized!
  }
  ```
- **Why it fails to prevent IDOR**:
  This is a purely functional RBAC check. An operator who possesses the `inventory:edit` permission in Tenant A satisfies this check completely. The filter has no concept of resource ownership, tenant boundary, or target device ID.

### 2.2 Direct Execution via Unvalidated `deviceId`
Once the filters pass, each controller receives `string deviceId` directly from the route URL.
The controllers then either:
1. Query the database directly by `DeviceID == deviceId` without filtering by `OrganizationID`:
   ```csharp
   var postureRecord = await _dbContext.DeviceSecurityPostures.FirstOrDefaultAsync(x => x.DeviceID == deviceId);
   ```
2. Or query `IAgentHubSessionCache`:
   ```csharp
   if (!_sessionCache.TryGetConnectionId(deviceId, out var connectionId))
   ...
   await _agentHubContext.Clients.Client(connectionId).<Action>(...);
   ```
Because `_sessionCache` is a server-wide in-memory cache indexing all connected agents across all organizations by GUID (`DeviceId`), obtaining a `connectionId` succeeds regardless of which organization owns the device. The server then dispatches the action directly to the remote agent.

---

## 3. Systematic Empirical Audit of All 10 Controllers

Below is the verified code trace for each of the 10 controllers.

```
========================================================================================================
CONTROLLER AUDIT SUMMARY MATRIX
========================================================================================================
#  Controller                     File Path & Lines          Endpoints Checked   IDOR Confirmed?
1  SecurityAuditController        SecurityAuditController.cs 2 actions           YES (BitLocker Keys!)
2  FileManagerController          FileManagerController.cs   9 actions           YES (Filesystem R/W/D)
3  ProcessesController            ProcessesController.cs     2 actions           YES (Process Terminate)
4  ServicesController             ServicesController.cs      2 actions           YES (Service Stop/Start)
5  RegistryController             RegistryController.cs      5 actions           YES (Registry Read/Write)
6  ScheduledTasksController       ScheduledTasksController.cs 5 actions          YES (RCE as SYSTEM)
7  SoftwareController             SoftwareController.cs      2 actions           YES (Software Uninstall)
8  EventLogsController            EventLogsController.cs     2 actions           YES (Logs Read/Wipe)
9  HardwareHealthController       HardwareHealthController.cs 1 action           YES (Telemetry Leak)
10 NetworkDiagController          NetworkDiagController.cs   4 actions           YES (Network Probe/Pivot)
========================================================================================================
```

---

### 3.1 Controller 1: `Server/API/SecurityAuditController.cs`
- **File**: `Server/API/SecurityAuditController.cs` (Lines 1 to 154)
- **Class Decorators**:
  - `[ServiceFilter(typeof(ApiAuthorizationFilter))]` (Line 18)
  - `[ApiController]` (Line 19)
  - `[Route("api/[controller]")]` (Line 20)
- **Injected Services**:
  - `AppDb _dbContext` (Line 23)
  - `IHubContext<AgentHub, IAgentHubClient> _agentHubContext` (Line 24)
  - `IAgentHubSessionCache _sessionCache` (Line 25)
  - `IDistributedCache _distributedCache` (Line 26)
  - *(Note: `IDataService` is NOT injected)*

#### Endpoints:
1. `GET api/SecurityAudit/{deviceId}` (`GetSecurityPosture`)
   - **Line**: 40–83
   - **Route / Attribute**: `[HttpGet("{deviceId}")]`, `[RequiresPermission("inventory:view")]`
   - **Trace**:
     - Line 44: `var postureRecord = await _dbContext.DeviceSecurityPostures.FirstOrDefaultAsync(x => x.DeviceID == deviceId);`
     - If record exists and `!refresh`, returns `postureRecord.PostureJson` directly.
     - Otherwise, calls `_sessionCache.TryGetConnectionId(deviceId, out var connectionId)` and dispatches `GetSecurityPosture(requestId)` over SignalR.
   - **Tenant Check**: None.
2. `GET api/SecurityAudit/{deviceId}/recovery-key` (`GetBitLockerRecoveryKey`)
   - **Line**: 85–152
   - **Route / Attribute**: `[HttpGet("{deviceId}/recovery-key")]`, `[RequiresPermission("inventory:edit")]`
   - **Trace**:
     - Line 92: `var postureRecord = await _dbContext.DeviceSecurityPostures.FirstOrDefaultAsync(x => x.DeviceID == deviceId);`
     - Lines 95–131: Inspects `postureRecord.BitLockerKeysJson` and `postureRecord.PostureJson` for drive key and returns it.
     - Lines 133–146: If not cached, looks up `_sessionCache.TryGetConnectionId(deviceId, out var connectionId)` and dispatches `GetBitLockerRecoveryKey(requestId, cleanDrive)` directly to the remote agent.
   - **Tenant Check**: None.
- **Audit Nuance / Clarification**: The audit report referred to `GET /api/SecurityAudit/{deviceId}/bitlocker` in its prose; the actual route in code is `GET /api/SecurityAudit/{deviceId}/recovery-key` (`SecurityAuditController.cs#L85`).

---

### 3.2 Controller 2: `Server/API/FileManagerController.cs`
- **File**: `Server/API/FileManagerController.cs` (Lines 1 to 365)
- **Class Decorators**:
  - `[Route("api/[controller]")]` (Line 21)
  - `[ApiController]` (Line 22)
  - `[ServiceFilter(typeof(ApiAuthorizationFilter))]` (Line 23)
- **Injected Services**:
  - `IHubContext<AgentHub, IAgentHubClient> _agentHubContext`
  - `IAgentHubSessionCache _sessionCache`
  - `IDataService _dataService` *(Injected at line 28, but only used on line 197 to add shared files for uploads!)*
  - `IExpiringTokenService _expiringTokenService`
  - `IDistributedCache _distributedCache`
  - `ILogger<FileManagerController> _logger`

#### Identifier Resolution Mechanism:
Lines 49–69 implement `TryGetConnectionId`:
```csharp
private bool TryGetConnectionId(string deviceId, [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out string? connectionId)
{
    if (_sessionCache.TryGetConnectionId(deviceId, out connectionId))
    {
        return true;
    }

    var match = _sessionCache.GetAllDevices().FirstOrDefault(d =>
        (d.ID != null && d.ID.Equals(deviceId, StringComparison.OrdinalIgnoreCase)) ||
        (d.DeviceName != null && d.DeviceName.Equals(deviceId, StringComparison.OrdinalIgnoreCase)) ||
        (d.SerialNumber != null && d.SerialNumber.Equals(deviceId, StringComparison.OrdinalIgnoreCase))
    );

    if (match != null && match.ID != null && _sessionCache.TryGetConnectionId(match.ID, out connectionId))
    {
        return true;
    }

    connectionId = null;
    return false;
}
```
**Critical Discovery**: This lookup matches not only on GUID (`d.ID`), but also on `DeviceName` or `SerialNumber` across all devices in the cache without tenant partitioning. An attacker who does not know another tenant's device GUID can simply specify common hostnames (e.g., `DESKTOP-1`, `DC01`, `FILESERVER`) or hardware serial numbers to execute file manager operations on cross-tenant endpoints!

#### Endpoints:
1. `GET api/FileManager/{deviceId}` (`GetDirectory`) — Lines 71–94. `[RequiresPermission("inventory:view")]`. Returns remote directory listings.
2. `DELETE api/FileManager/{deviceId}` (`DeleteItem`) — Lines 96–124. `[RequiresPermission("inventory:delete")]`. Deletes arbitrary remote files or folders.
3. `GET api/FileManager/{deviceId}/download` (`DownloadFile`) — Lines 126–177. `[RequiresPermission("inventory:view")]`. Downloads arbitrary remote files as binary stream.
4. `POST api/FileManager/{deviceId}/upload` (`UploadFile`) — Lines 179–213. `[RequiresPermission("inventory:edit")]`. Uploads and writes arbitrary files into `targetDirectory` on the remote endpoint.
5. `POST api/FileManager/{deviceId}/rename` (`RenameItem`) — Lines 215–243. `[RequiresPermission("inventory:edit")]`. Renames remote files.
6. `POST api/FileManager/{deviceId}/move` (`MoveItem`) — Lines 245–273. `[RequiresPermission("inventory:edit")]`. Moves remote files.
7. `POST api/FileManager/{deviceId}/copy` (`CopyItem`) — Lines 275–303. `[RequiresPermission("inventory:edit")]`. Copies remote files.
8. `POST api/FileManager/{deviceId}/create-directory` (`CreateDirectory`) — Lines 305–333. `[RequiresPermission("inventory:edit")]`. Creates remote directories.
9. `POST api/FileManager/{deviceId}/create-file` (`CreateFile`) — Lines 335–363. `[RequiresPermission("inventory:edit")]`. Creates remote files.
- **Tenant Check**: None on any of the 9 endpoints.

---

### 3.3 Controller 3: `Server/API/ProcessesController.cs`
- **File**: `Server/API/ProcessesController.cs` (Lines 1 to 88)
- **Class Decorators**:
  - `[ServiceFilter(typeof(ApiAuthorizationFilter))]` (Line 13)
  - `[ApiController]` (Line 14)
  - `[Route("api/[controller]")]` (Line 15)
- **Injected Services**: `IHubContext<AgentHub, IAgentHubClient>`, `IAgentHubSessionCache`, `IDistributedCache`.

#### Endpoints:
1. `GET api/Processes/{deviceId}` (`GetProcesses`) — Lines 32–55. `[RequiresPermission("inventory:view")]`. Calls `_sessionCache.TryGetConnectionId(deviceId, out var connectionId)` and retrieves full process list (PID, process name, command line, memory/CPU usage).
2. `POST api/Processes/{deviceId}/kill` (`KillProcess`) — Lines 57–80. `[RequiresPermission("inventory:edit")]`. Dispatches `_agentHubContext.Clients.Client(connectionId).KillProcess(requestId, request.ProcessId, request.ProcessName)` to terminate processes on the remote machine.
- **Tenant Check**: None.

---

### 3.4 Controller 4: `Server/API/ServicesController.cs`
- **File**: `Server/API/ServicesController.cs` (Lines 1 to 89)
- **Class Decorators**:
  - `[ServiceFilter(typeof(ApiAuthorizationFilter))]` (Line 13)
  - `[ApiController]` (Line 14)
  - `[Route("api/[controller]")]` (Line 15)
- **Injected Services**: `IHubContext<AgentHub, IAgentHubClient>`, `IAgentHubSessionCache`, `IDistributedCache`.

#### Endpoints:
1. `GET api/Services/{deviceId}` (`GetServices`) — Lines 32–55. `[RequiresPermission("inventory:view")]`. Retrieves all Windows/system services, startup types, and statuses.
2. `POST api/Services/{deviceId}/control` (`ControlService`) — Lines 57–81. `[RequiresPermission("inventory:edit")]`. Dispatches `ControlService(requestId, request.ServiceName, request.Action, request.StartupType)`.
   - Supported actions: `start`, `stop`, `restart`, `setStartupType`.
   - Allows disabling antivirus or stopping critical tenant services.
- **Tenant Check**: None.

---

### 3.5 Controller 5: `Server/API/RegistryController.cs`
- **File**: `Server/API/RegistryController.cs` (Lines 1 to 182)
- **Class Decorators**:
  - `[ServiceFilter(typeof(ApiAuthorizationFilter))]` (Line 13)
  - `[ApiController]` (Line 14)
  - `[Route("api/[controller]")]` (Line 15)
- **Injected Services**: `IHubContext<AgentHub, IAgentHubClient>`, `IAgentHubSessionCache`, `IDistributedCache`.

#### Endpoints:
1. `GET api/Registry/{deviceId}` (`GetRegistryKey`) — Lines 32–55. `[RequiresPermission("inventory:view")]`. Reads registry keys, subkeys, and value payloads.
2. `POST api/Registry/{deviceId}/create-key` (`CreateKey`) — Lines 57–80. `[RequiresPermission("inventory:edit")]`. Creates registry keys.
3. `POST api/Registry/{deviceId}/delete-key` (`DeleteKey`) — Lines 82–105. `[RequiresPermission("inventory:edit")]`. Deletes registry keys.
4. `POST api/Registry/{deviceId}/set-value` (`SetValue`) — Lines 107–130. `[RequiresPermission("inventory:edit")]`. Writes arbitrary registry values (`REG_SZ`, `REG_DWORD`, etc.). Can be used to establish persistence via `HKLM\...\Run`.
5. `POST api/Registry/{deviceId}/delete-value` (`DeleteValue`) — Lines 132–155. `[RequiresPermission("inventory:edit")]`. Deletes registry values.
- **Tenant Check**: None across all 5 actions.

---

### 3.6 Controller 6: `Server/API/ScheduledTasksController.cs`
- **File**: `Server/API/ScheduledTasksController.cs` (Lines 1 to 191)
- **Class Decorators**:
  - `[ServiceFilter(typeof(ApiAuthorizationFilter))]` (Line 13)
  - `[ApiController]` (Line 14)
  - `[Route("api/[controller]")]` (Line 15)
- **Injected Services**: `IHubContext<AgentHub, IAgentHubClient>`, `IAgentHubSessionCache`, `IDistributedCache`.

#### Endpoints:
1. `GET api/ScheduledTasks/{deviceId}` (`GetScheduledTasks`) — Lines 32–55. `[RequiresPermission("inventory:view")]`. Enumerates scheduled tasks on remote endpoint.
2. `POST api/ScheduledTasks/{deviceId}/run` (`RunTask`) — Lines 57–80. `[RequiresPermission("inventory:edit")]`. Triggers execution of an existing scheduled task.
3. `POST api/ScheduledTasks/{deviceId}/state` (`SetTaskState`) — Lines 82–105. `[RequiresPermission("inventory:edit")]`. Enables or disables scheduled tasks.
4. `POST api/ScheduledTasks/{deviceId}/delete` (`DeleteTask`) — Lines 107–130. `[RequiresPermission("inventory:edit")]`. Deletes scheduled tasks.
5. `POST api/ScheduledTasks/{deviceId}/create` (`CreateTask`) — Lines 132–169. `[RequiresPermission("inventory:edit")]`:
   ```csharp
   await _agentHubContext.Clients.Client(connectionId).CreateScheduledTask(
       requestId,
       request.TaskName.Trim(),
       request.ActionPath.Trim(),
       request.Arguments,
       request.TriggerType ?? "DAILY",
       request.StartTime ?? "00:00",
       request.RunAsSystem // <-- Defaults to true!
   );
   ```
   **Critical Impact**: The attacker can provide any executable path (e.g. `powershell.exe`) and arguments, with `RunAsSystem = true`. The agent creates this task with NT AUTHORITY\SYSTEM privileges. This achieves **instant, unrestricted cross-tenant Remote Code Execution**.
- **Tenant Check**: None.

---

### 3.7 Controller 7: `Server/API/SoftwareController.cs`
- **File**: `Server/API/SoftwareController.cs` (Lines 1 to 204)
- **Class Decorators**:
  - `[ServiceFilter(typeof(ApiAuthorizationFilter))]` (Line 20)
  - `[ApiController]` (Line 21)
  - `[Route("api/[controller]")]` (Line 22)
- **Injected Services**: `AppDb _dbContext`, `IHubContext<AgentHub, IAgentHubClient>`, `IAgentHubSessionCache`, `IDistributedCache`.

#### Endpoints:
1. `GET api/Software/{deviceId}` (`GetSoftware`) — Lines 42–152. `[RequiresPermission("inventory:view")]`.
   - Lines 46–49: Reads installed software from `_dbContext.DeviceSoftware.Where(x => x.DeviceID == deviceId)`.
   - Lines 66–88: If refresh or empty, queries `_sessionCache` and dispatches `GetSoftwareList` to agent.
   - Updates `_dbContext.DeviceSoftware` on line 138.
   - No organization check on database query or agent call.
2. `POST api/Software/{deviceId}/uninstall` (`UninstallSoftware`) — Lines 154–196. `[RequiresPermission("inventory:edit")]`.
   - Lines 158–166: Queries `_sessionCache.TryGetConnectionId(deviceId, out var connectionId)` and dispatches `UninstallSoftware(requestId, request.Name, request.UninstallString)`.
   - Triggers uninstallation of arbitrary software on cross-tenant endpoints.
- **Tenant Check**: None.

---

### 3.8 Controller 8: `Server/API/EventLogsController.cs`
- **File**: `Server/API/EventLogsController.cs` (Lines 1 to 98)
- **Class Decorators**:
  - `[ServiceFilter(typeof(ApiAuthorizationFilter))]` (Line 13)
  - `[ApiController]` (Line 14)
  - `[Route("api/[controller]")]` (Line 15)
- **Injected Services**: `IHubContext<AgentHub, IAgentHubClient>`, `IAgentHubSessionCache`, `IDistributedCache`.

#### Endpoints:
1. `GET api/EventLogs/{deviceId}` (`GetEventLogs`) — Lines 32–66. `[RequiresPermission("inventory:view")]`. Dispatches `GetEventLogs(requestId, channel ?? "System", level, max, query)` to remote agent. Returns raw event logs (including Security and System logs).
2. `POST api/EventLogs/{deviceId}/clear` (`ClearLog`) — Lines 68–91. `[RequiresPermission("inventory:edit")]`. Dispatches `ClearEventLog(requestId, request.Channel ?? "System")` to remote agent. Erases event logs across tenant boundaries, wiping forensic audit trails.
- **Tenant Check**: None.

---

### 3.9 Controller 9: `Server/API/HardwareHealthController.cs`
- **File**: `Server/API/HardwareHealthController.cs` (Lines 1 to 57)
- **Class Decorators**:
  - `[ServiceFilter(typeof(ApiAuthorizationFilter))]` (Line 13)
  - `[ApiController]` (Line 14)
  - `[Route("api/[controller]")]` (Line 15)
- **Injected Services**: `IHubContext<AgentHub, IAgentHubClient>`, `IAgentHubSessionCache`, `IDistributedCache`.

#### Endpoints:
1. `GET api/HardwareHealth/{deviceId}` (`GetHardwareHealth`) — Lines 32–55. `[RequiresPermission("inventory:view")]`. Dispatches `GetHardwareHealth(requestId)` to remote agent, returning hardware health sensors, temperatures, drive SMART data, and battery status.
- **Tenant Check**: None.

---

### 3.10 Controller 10: `Server/API/NetworkDiagController.cs`
- **File**: `Server/API/NetworkDiagController.cs` (Lines 1 to 170)
- **Class Decorators**:
  - `[ServiceFilter(typeof(ApiAuthorizationFilter))]` (Line 16)
  - `[ApiController]` (Line 17)
  - `[Route("api/[controller]")]` (Line 18)
- **Injected Services**: `AppDb _dbContext`, `IHubContext<AgentHub, IAgentHubClient>`, `IAgentHubSessionCache`, `IDistributedCache`.

#### Endpoints:
1. `GET api/NetworkDiag/{deviceId}` (`GetNetworkDiagnostics`) — Lines 38–81. `[RequiresPermission("inventory:view")]`. Retrieves network adapters, IPs, gateways, DNS servers from DB or live agent without tenant validation.
2. `POST api/NetworkDiag/{deviceId}/flush-dns` (`FlushDns`) — Lines 83–106. `[RequiresPermission("inventory:edit")]`. Clears DNS resolver cache on foreign tenant endpoint.
3. `POST api/NetworkDiag/{deviceId}/ping` (`RunPing`) — Lines 108–132. `[RequiresPermission("inventory:view")]`. Executes network ping from target agent to arbitrary host (`request.TargetHost`).
4. `POST api/NetworkDiag/{deviceId}/traceroute` (`RunTraceroute`) — Lines 134–157. `[RequiresPermission("inventory:view")]`. Executes traceroute from target agent to arbitrary host (`request.TargetHost`).
   - Allows an attacker to use foreign tenant machines as network probes to scan internal subnets or external targets.
- **Tenant Check**: None.

---

## 4. Comparison with Secure Implementations in Zepwire

The vulnerability in the 10 controllers is made stark by contrasting them with existing controllers in the same codebase that properly enforce device and tenant authorization.

### 4.1 Secure Reference: `Server/API/ScriptingController.cs`
In `ScriptingController.cs` (`ExecuteCommand`, lines 59–105):
```csharp
string? orgId = null;

if (Request.HttpContext.User.Identity?.IsAuthenticated == true)
{
    var username = Request.HttpContext.User.Identity.Name;
    var userResult = await _dataService.GetUserByName($"{username}");

    if (!userResult.IsSuccess)
    {
        return Unauthorized();
    }

    if (!_dataService.DoesUserHaveAccessToDevice(deviceID, userResult.Value))
    {
        return Unauthorized();
    }
    
    orgId = userResult.Value.OrganizationID;
}
else if (!Request.Headers.TryGetOrganizationId(out orgId))
{
    return Unauthorized();
}
...
if (!_serviceSessionCache.TryGetByDeviceId(deviceID, out var device))
{
    return NotFound();
}

if (!_serviceSessionCache.TryGetConnectionId(deviceID, out var connectionId))
{
    return NotFound();
}

if (device.OrganizationID != orgId)
{
    return Unauthorized();
}
```
**Key Defenses Demonstrated in `ScriptingController`**:
1. Resolves caller from `User.Identity.Name` using `_dataService.GetUserByName`.
2. Calls `_dataService.DoesUserHaveAccessToDevice(deviceID, userResult.Value)`.
3. Validates fallback for API keys via `Request.Headers.TryGetOrganizationId(out orgId)`.
4. Retrieves `device` and explicitly asserts `device.OrganizationID == orgId`.

### 4.2 Secure Reference: `Server/API/DevicesController.cs`
In `DevicesController.cs`, methods `Get` (L87–107), `Update` (L132–153), `Delete` (L209–220), `TriggerWingetUpgrade` (L243–254), `UpdateTags` (L284–290), and `UpdateNotes` (L300–306) all invoke:
```csharp
var userResult = await _dataService.GetUserByName($"{User.Identity.Name}");
if (!userResult.IsSuccess || !_dataService.DoesUserHaveAccessToDevice(id, userResult.Value))
{
    return Unauthorized();
}
```

### 4.3 Additional Codebase Finding: Missed Endpoint in `DevicesController.cs`
During verification of `DevicesController.cs`, we discovered an omitted check at line 265:
```csharp
[HttpPost("{deviceId}/scan")]
[ServiceFilter(typeof(ApiAuthorizationFilter))]
[RequiresPermission("inventory:view")]
public async Task<IActionResult> TriggerScan(string deviceId)
{
    if (_serviceSessionCache.TryGetConnectionId(deviceId, out var connectionId))
    {
        await _agentHubContext.Clients.Client(connectionId).TriggerHeartbeat();
        return Ok(new { Message = "Scan command sent to agent." });
    }

    return NotFound("Agent is offline or not found.");
}
```
Notice that unlike the other 6 device operations in `DevicesController`, `TriggerScan` omitted the `DoesUserHaveAccessToDevice` check, allowing cross-tenant scan triggering. This demonstrates that ad-hoc, per-action authorization checks are prone to developer omission.

---

## 5. Architectural Analysis of `DataService.DoesUserHaveAccessToDevice`

The implementation in `Server/Services/DataService.cs#L1044-L1077` is central to both the problem and the solution:

```csharp
public bool DoesUserHaveAccessToDevice(string deviceId, ZepwireUser zepwireUser)
{
    if (zepwireUser is null)
    {
        return false;
    }

    using var dbContext = _appDbFactory.GetContext();

    return dbContext.Devices.Any(device =>
        device.ID == deviceId &&
        (zepwireUser.IsServerAdmin ||
         device.OrganizationID == zepwireUser.OrganizationID ||
         (zepwireUser.IsAdministrator && dbContext.Organizations.Any(o => o.ID == device.OrganizationID && o.ParentOrganizationId == zepwireUser.OrganizationID))) &&
        (zepwireUser.IsAdministrator ||
         zepwireUser.IsServerAdmin ||
         UserHasPermission(zepwireUser, "inventory:view") ||
         (device.DeviceGroup != null &&
          device.DeviceGroup.Users.Any(user => user.Id == zepwireUser.Id))));
}
```

### Analysis of Logic:
1. **Host Server Admin Bypass**: If `zepwireUser.IsServerAdmin`, full cross-tenant device access is permitted.
2. **Direct Tenant Boundary**: Checks `device.OrganizationID == zepwireUser.OrganizationID`.
3. **MSP Sub-Organization Hierarchy**: If `zepwireUser.IsAdministrator`, permits access if the device belongs to a child organization (`o.ParentOrganizationId == zepwireUser.OrganizationID`).
4. **Device Groups & Role Scoping**: Ensures that non-admin users belong to the assigned `DeviceGroup` or have general `inventory:view` permissions.

### Handling API Key Authentication:
When a request is authenticated via an API key, `http.User.Identity?.IsAuthenticated` is false, but `ApiAuthorizationFilter.cs#L205` populates:
```csharp
http.Request.Headers["OrganizationID"] = apiToken.OrganizationID;
```
Therefore, device access validation must support both session-authenticated users and API keys:
- For authenticated user sessions: `_dataService.DoesUserHaveAccessToDevice(deviceId, user)`
- For API keys: verify `dbContext.Devices.Any(d => d.ID == deviceId && d.OrganizationID == headerOrgId)`

---

## 6. Defensive Remediation Implementation Design

Because ad-hoc validation in each action method is error-prone (as demonstrated by `DevicesController.TriggerScan`), a unified, declarative action filter should be deployed.

### 6.1 Architecture: `ValidateDeviceAccessAttribute` and Filter

Create `Server/Auth/ValidateDeviceAccessAttribute.cs`:
```csharp
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Zepwire.Server.Services;
using System.Net;

namespace Zepwire.Server.Auth;

[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method)]
public class ValidateDeviceAccessAttribute : TypeFilterAttribute
{
    public ValidateDeviceAccessAttribute(string routeParameterName = "deviceId") 
        : base(typeof(ValidateDeviceAccessFilter))
    {
        Arguments = new object[] { routeParameterName };
    }
}

public class ValidateDeviceAccessFilter : IAsyncActionFilter
{
    private readonly string _routeParameterName;
    private readonly IDataService _dataService;
    private readonly IAppDbFactory _dbFactory;

    public ValidateDeviceAccessFilter(string routeParameterName, IDataService dataService, IAppDbFactory dbFactory)
    {
        _routeParameterName = routeParameterName;
        _dataService = dataService;
        _dbFactory = dbFactory;
    }

    public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        if (!context.ActionArguments.TryGetValue(_routeParameterName, out var deviceIdObj) || 
            deviceIdObj is not string deviceId || 
            string.IsNullOrWhiteSpace(deviceId))
        {
            // If action parameter is not found by name, check route values
            if (context.RouteData.Values.TryGetValue(_routeParameterName, out var routeVal) && routeVal is string rStr)
            {
                deviceId = rStr;
            }
            else
            {
                await next();
                return;
            }
        }

        var http = context.HttpContext;

        // 1. Session-authenticated user
        if (http.User.Identity?.IsAuthenticated == true)
        {
            var userResult = await _dataService.GetUserByName($"{http.User.Identity.Name}");
            if (!userResult.IsSuccess || !_dataService.DoesUserHaveAccessToDevice(deviceId, userResult.Value))
            {
                context.Result = new NotFoundObjectResult("Device not found or access denied.");
                return;
            }

            await next();
            return;
        }

        // 2. API Key authentication
        if (http.Request.Headers.TryGetValue("OrganizationID", out var orgHeader) && 
            !string.IsNullOrWhiteSpace(orgHeader))
        {
            var orgId = orgHeader.ToString();
            using var db = _dbFactory.GetContext();
            var hasAccess = db.Devices.Any(d => d.ID == deviceId && d.OrganizationID == orgId);
            if (!hasAccess)
            {
                context.Result = new NotFoundObjectResult("Device not found or access denied.");
                return;
            }

            await next();
            return;
        }

        context.Result = new UnauthorizedResult();
    }
}
```

### 6.2 Application Across Controllers
Apply `[ValidateDeviceAccess]` at the class level on:
1. `SecurityAuditController`
2. `FileManagerController` (and update `TryGetConnectionId` to never bypass the validated `deviceId`)
3. `ProcessesController`
4. `ServicesController`
5. `RegistryController`
6. `ScheduledTasksController`
7. `SoftwareController`
8. `EventLogsController`
9. `HardwareHealthController`
10. `NetworkDiagController`
11. `DevicesController.TriggerScan` (or apply at class level with `routeParameterName: "id"` where appropriate)

---

## 7. Conclusion

Finding 5 from the Security Audit Report is **fully confirmed**. The lack of tenant authorization across these 10 controllers represents a critical architectural vulnerability that allows complete cross-tenant compromise of managed endpoints, including arbitrary file theft/tampering, BitLocker key extraction, and remote code execution as SYSTEM via scheduled tasks.
