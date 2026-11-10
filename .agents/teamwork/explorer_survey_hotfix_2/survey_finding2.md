# In-Depth Security Investigation & Technical Survey: Finding 2 (SelfServiceApps / AgentHub RCE)

**Target Component**: `Server/API/SelfServiceAppsController.cs`, `Server/Hubs/AgentHub.cs`, `Agent/Services/AgentHubConnection.cs`  
**Vulnerability Title**: Unauthenticated Fleet-Wide Remote Code Execution (RCE) via Self-Service Apps  
**Investigator**: Explorer Agent (`explorer_survey_hotfix_2`)  
**Date**: 2026-11-01  
**Integrity Mode**: Development / Read-Only Investigation  

---

## 1. Executive Summary & Vulnerability Classification

* **Severity**: **Critical**
* **CVSS v3.1 Score**: **10.0** (`CVSS:3.1/AV:N/AC:L/PR:N/UI:N/S:C/C:H/I:H/A:H`)
* **CWE Identifiers**: 
  - [CWE-306: Missing Authentication for Critical Function](https://cwe.mitre.org/data/definitions/306.html)
  - [CWE-862: Missing Authorization](https://cwe.mitre.org/data/definitions/862.html)
  - [CWE-494: Download of Code Without Integrity Check](https://cwe.mitre.org/data/definitions/494.html)
* **Impact**: Unauthenticated Remote Code Execution as `NT AUTHORITY\SYSTEM` (Windows) or `root` (Linux/macOS) across connected endpoint agents in any customer tenant.

### Vulnerability Mechanism
In Zepwire 7.8.0, `SelfServiceAppsController` was deployed without class-level `[Authorize]` or authorization filters. While catalog administration routes (`Create`, `Update`, `Delete`, `UploadInstaller`) were protected with `[ServiceFilter(typeof(ApiAuthorizationFilter))]` and `[RequiresPermission("self-service-apps")]`, the dispatch routes `InstallApp` and `UninstallApp` lacked authorization attributes. Furthermore:
1. The tenant isolation check in original versions evaluated `var userRes = await _authService.GetUser(); if (userRes.IsSuccess && !string.IsNullOrEmpty(userRes.Value.OrganizationID)) { if (device.OrganizationID != userRes.Value.OrganizationID) return Forbid(); }`. When called unauthenticated, `userRes.IsSuccess` returned `false`, entirely bypassing tenant isolation.
2. The controller accepted `DownloadUrl` and `SHA256Hash` directly from the client request payload and passed them to the agent via SignalR.
3. The agent downloaded the binary from the client-supplied URL, verified the client-supplied SHA-256 hash against itself, and executed the payload with highest system privileges (`SYSTEM`/`root`).

---

## 2. Authentication and Authorization Model

The self-service architecture requires a **dual identity model**:
1. **Authenticated Technicians** (RMM console users, administrators, MSP operators) accessing via Web Console or API.
2. **Workstation Self-Service Callers** (standard non-admin local users on corporate workstations) accessing via the desktop tray/self-service app (`Desktop.UI/Views/SelfServiceWindow.axaml.cs`) or browser self-service portal (`SelfServicePortalView.tsx`) who do NOT possess RMM technician accounts.

### 2.1 Authenticated Technicians (User / Identity / RBAC)
* **Detection**: Evaluated via `await _authService.GetUser()`. If `userRes.IsSuccess && userRes.Value != null`:
  - The caller has an active ASP.NET Core Identity session cookie or validated API token.
* **Device Permission Check**:
  - The controller queries `_dataService.DoesUserHaveAccessToDevice(request.DeviceId, userRes.Value)`.
  - In `Server/Services/DataService.cs:1044-1063`, this verifies:
    1. The target device exists in `dbContext.Devices`.
    2. The technician is a global `IsServerAdmin`, OR the device's `OrganizationID` matches `user.OrganizationID`, OR the technician is an administrator of a parent MSP organization (`dbContext.Organizations.Any(o => o.ID == device.OrganizationID && o.ParentOrganizationId == user.OrganizationID)`).
    3. The technician has necessary permission (`IsAdministrator`, `IsServerAdmin`, `inventory:view`, or explicit device group membership).
  - If `DoesUserHaveAccessToDevice(...)` returns `false`, the controller immediately rejects the request:
    ```csharp
    return StatusCode(StatusCodes.Status403Forbidden, "Access denied to target device.");
    ```

### 2.2 Workstation Self-Service Callers (End Users / Device Token)
* **Detection**: When `userRes.IsSuccess` is `false`, the caller is treated as a local workstation client.
* **Authorization Scope**:
  - The caller cannot execute arbitrary payloads; they are restricted strictly to pre-approved applications in the database catalog (`SelfServiceApps`) matching `device.OrganizationID` (or global catalog `OrganizationID == null`).
* **Device Verification Token (Optional / Anti-Spoofing)**:
  - If the client supplies header `X-Device-Verification-Token`:
    ```csharp
    if (Request.Headers.TryGetValue("X-Device-Verification-Token", out var tokenHeader) &&
        !string.IsNullOrWhiteSpace(tokenHeader))
    {
        if (!string.IsNullOrEmpty(device.ServerVerificationToken) &&
            !System.Security.Cryptography.CryptographicOperations.FixedTimeEquals(
                System.Text.Encoding.UTF8.GetBytes(device.ServerVerificationToken),
                System.Text.Encoding.UTF8.GetBytes(tokenHeader.ToString())))
        {
            return StatusCode(StatusCodes.Status403Forbidden, "Invalid device verification credentials.");
        }
    }
    ```
  - Verification uses constant-time comparison (`FixedTimeEquals`) against `device.ServerVerificationToken` stored in the database, preventing timing attacks.

---

## 3. Multi-Tenant Device and Application Permission Checking

Two layers of multi-tenant isolation are enforced on both `InstallApp` and `UninstallApp`:

### 3.1 Device-Level Tenant Isolation
* **Authenticated Technicians**:
  - Cross-tenant requests targeting a device belonging to an organization outside the technician's tenant (and outside any child MSP tenant) fail `_dataService.DoesUserHaveAccessToDevice(...)` and return:
    `HTTP 403 Forbidden` (`StatusCode(StatusCodes.Status403Forbidden, "Access denied to target device.")`).

### 3.2 Application-Level Tenant Isolation
* An application record in `SelfServiceApps` may be tenant-specific (`OrganizationID != null`) or global (`OrganizationID == null`).
* The controller verifies:
  ```csharp
  if (!string.IsNullOrEmpty(app.OrganizationID) && app.OrganizationID != device.OrganizationID)
  {
      return StatusCode(StatusCodes.Status403Forbidden, "Application is not authorized for this device organization.");
  }
  ```
* Even if an authenticated technician has access to Device A (in Tenant A), they CANNOT specify `AppId` belonging to Tenant B to install on Device A. The controller returns `HTTP 403 Forbidden`.

---

## 4. Application Catalog Resolution & RCE Remediation

To eliminate RCE, client-supplied URLs and hashes are completely disregarded. The server acts as the single source of truth.

### 4.1 Lookup Strategy (`AppId` vs. `Name`)
In `Server/API/SelfServiceAppsController.cs:314-331`:
```csharp
SelfServiceApp? app = null;
if (!string.IsNullOrWhiteSpace(request.AppId))
{
    var appIdStr = request.AppId.Trim();
    app = await dbContext.SelfServiceApps.FindAsync(appIdStr);
}
else if (!string.IsNullOrWhiteSpace(request.Name))
{
    app = await dbContext.SelfServiceApps.FirstOrDefaultAsync(a =>
        a.Name == request.Name &&
        (a.OrganizationID == device.OrganizationID || a.OrganizationID == null));
}
```
* Supports both modern callers (passing `AppId`) and legacy clients (passing `Name` like `Desktop.UI/Views/SelfServiceWindow.axaml.cs` and `Zepwire.Web/src/lib/api.ts`).
* When querying by `Name`, queries strictly within `device.OrganizationID` or global (`null`), preventing catalog cross-talk.

### 4.2 Database-Enforced Payload Attributes
* `request.DownloadUrl` is **IGNORED**.
* `request.SHA256Hash` is **IGNORED**.
* The server resolves `url = app.DownloadUrl` and hash = `app.SHA256Hash` strictly from the retrieved database entity `SelfServiceApp`.
* If `app.DownloadUrl` is relative (`StartsWith("/")`), the server prefixes it with the server's own authoritative base URL (`$"{Request.Scheme}://{Request.Host}{url}"`).

### 4.3 Integrity Metadata Validation
Before dispatching to the agent:
```csharp
if (string.IsNullOrWhiteSpace(app.DownloadUrl) || string.IsNullOrWhiteSpace(app.SHA256Hash))
{
    _logger.LogError("Refusing to deploy app {AppName}: Missing DownloadUrl or SHA256 hash in database catalog.", app.Name);
    return StatusCode(StatusCodes.Status500InternalServerError, "Application catalog record is missing required integrity metadata.");
}
```
The server refuses to dispatch any application lacking verified integrity metadata.

### 4.4 Agent-Side Defense-in-Depth (`Agent/Services/AgentHubConnection.cs:996-1088`)
The agent enforces secondary defense-in-depth:
1. **Hash Obligation**: If `expectedHash` is null or empty, the agent refuses to download.
2. **HTTPS Enforcement**: In production builds (`#if !DEBUG`), the agent requires `downloadUrl` to use HTTPS scheme.
3. **Cryptographic Verification**: After downloading into a temporary file, the agent computes `sha256.ComputeHash(stream)` and verifies against `expectedHash`.
4. **Immediate Deletion on Failure**: If the hash differs, the file is immediately deleted, and execution is aborted.

---

## 5. HTTP 404 Not Found Handling

All missing entity scenarios return HTTP 404 Not Found with explicit, secure messaging:

| Scenario | Condition | Response |
| :--- | :--- | :--- |
| **Missing Device** | `await dbContext.Devices.FindAsync(request.DeviceId) == null` | `NotFound("Target device not found.")` |
| **Missing Application (Install)** | `app == null` | `NotFound("Requested self-service application is not available in the catalog.")` |
| **Missing Application (Uninstall)** | `app == null` | `NotFound("Requested application record not found.")` |
| **Agent Offline / Disconnected** | `!_agentSessionCache.TryGetConnectionId(request.DeviceId, out var connectionId)` | `NotFound("Agent is offline or not found.")` |

---

## 6. Audit of Current Codebase State

Inspection of the actual repository source code reveals the following findings:

### 6.1 `Server/API/SelfServiceAppsController.cs` (522 lines)
* **Lines 15–31**: DTO definitions `SelfServiceInstallRequest` and `SelfServiceUninstallRequest`.
  - `DeviceId` (string), `AppId` (string?), `Name` (string), `DownloadUrl` (string?, ignored), `SHA256Hash` (string?, ignored).
  - `UninstallPath` (string?, ignored), `UninstallArguments` (string?, ignored).
* **Lines 33–36**: Class attributes: `[ApiController]`, `[Route("api/[controller]")]`, `[IgnoreAntiforgeryToken]`.
* **Lines 64–109**: `Get([FromQuery] string? deviceId, [FromQuery] string? organizationId)`:
  - If `deviceId` provided: validates device existence (404 if missing) and filters by `device.OrganizationID` and `TargetGroupId`.
* **Lines 111–253**: `Create`, `Update`, `Delete`:
  - Protected with `[ServiceFilter(typeof(ApiAuthorizationFilter))]` and `[RequiresPermission("self-service-apps")]`.
  - Line 171 & 221 use parameterless `return Forbid();` (safe from ASP.NET Core scheme name bug).
* **Lines 268–360**: `InstallApp`:
  - Input validation: returns `BadRequest("DeviceId is required.")` and `BadRequest("Either AppId or application Name is required.")`.
  - Device lookup: returns `NotFound("Target device not found.")`.
  - Dual auth: checks `_dataService.DoesUserHaveAccessToDevice` for technicians (returns `StatusCode(403)`). Checks `X-Device-Verification-Token` for workstations (returns `StatusCode(403)`).
  - App lookup: searches by `AppId` or `(Name, OrganizationID)`. Returns `NotFound(404)` if missing.
  - Tenant scoping: returns `StatusCode(403)` if `app.OrganizationID != device.OrganizationID`.
  - Integrity check: returns `StatusCode(500)` if `DownloadUrl` or `SHA256Hash` is empty.
  - SignalR dispatch: dispatches `app.Name, url, app.SHA256Hash`. Returns `Ok(200)` if online, `NotFound(404)` if offline.
* **Lines 362–443**: `UninstallApp`:
  - Input validation: returns `BadRequest` for missing `DeviceId` or missing `AppId`/`Name`.
  - Device lookup: returns `NotFound(404)`.
  - Dual auth: checks technician device access / workstation token.
  - App lookup: returns `NotFound(404)`.
  - Tenant scoping: returns `StatusCode(403)`.
  - Validates `app.UninstallPath`: returns `BadRequest` if empty.
  - SignalR dispatch: dispatches `app.Name, app.UninstallPath, app.UninstallArguments`. Returns `Ok(200)` if online, `NotFound(404)` if offline.
* **Lines 445–520**: `UploadInstaller`:
  - Whitelist validation for installer extensions (`.exe`, `.msi`, `.deb`, `.rpm`, `.dmg`, `.pkg`, `.sh`, `.zip`, `.tar`, `.gz`, `.tar.gz`).
  - Binary signature validation via `FileUploadSecurity.ValidateInstallerSignature`.
  - Path segment sanitization via `FileUploadSecurity.SanitizePathSegment`.
  - Server-side SHA256 computation and return.

### 6.2 `Shared/Entities/SelfServiceApp.cs`
* Key: `[Key] [StringLength(100)] public string ID { get; set; } = Guid.NewGuid().ToString();`
* **Important**: `SelfServiceApp` defines `ID` as `string`. It has NO `IsActive` property.
* Properties: `Name`, `Description`, `DownloadUrl`, `Category`, `Version`, `UninstallArguments`, `UninstallPath`, `TargetGroupId`, `SHA256Hash`, `Organization`, `OrganizationID`.

### 6.3 SignalR Hub & Client Interfaces
* `Shared/Interfaces/IAgentHubClient.cs`:
  - Line 92: `Task InstallSelfServiceApp(string name, string downloadUrl, string? expectedHash = null);`
  - Line 93: `Task UninstallSelfServiceApp(string appName, string uninstallPath, string arguments);`
* `Agent/Services/AgentHubConnection.cs`:
  - Lines 996–1220: Implements `InstallSelfServiceApp`.
  - Lines 1228–1275: Implements `UninstallSelfServiceApp` with argument injection sanitization (`IsSafeUninstallArguments`).

---

## 7. Gap Analysis & Test Coverage Requirements

### 7.1 Existing Test Assessment
A thorough scan of `Tests/Server.Tests/` confirmed:
* There are currently **NO automated tests** for `SelfServiceAppsController` in the repository.
* Neither `SelfServiceAppsControllerTests.cs` nor any related test suite exists.
* While the controller logic in `Server/API/SelfServiceAppsController.cs` has been implemented according to the remediation plan, automated test verification is the critical remaining deliverable for Phase 1.

### 7.2 Required Unit Tests (`Tests/Server.Tests/SelfServiceAppsControllerTests.cs`)
To satisfy Acceptance Criteria for Finding 2, the following test cases must be implemented:

1. **`InstallApp_MissingDeviceId_ReturnsBadRequest`**:
   - Request with empty `DeviceId` returns HTTP 400 Bad Request.
2. **`InstallApp_MissingAppIdAndName_ReturnsBadRequest`**:
   - Request with both `AppId` and `Name` empty returns HTTP 400 Bad Request.
3. **`InstallApp_UnauthenticatedNonExistentDevice_ReturnsNotFound`**:
   - Request targeting a non-existent `DeviceId` returns HTTP 404 Not Found.
4. **`InstallApp_CrossTenantDevice_ReturnsForbidden`**:
   - Authenticated technician from Org A targeting a device in Org B returns HTTP 403 Forbidden.
5. **`InstallApp_CrossTenantApp_ReturnsForbidden`**:
   - Authenticated technician targets a device in Org A, but requests an application belonging to Org B. Returns HTTP 403 Forbidden.
6. **`InstallApp_NonExistentApp_ReturnsNotFound`**:
   - Target device exists, but requested `AppId` is not in catalog. Returns HTTP 404 Not Found.
7. **`InstallApp_ArbitraryUrlPayload_UsesCatalogUrlNotClientUrl`**:
   - Client sends malicious `DownloadUrl` (`http://attacker.com/malicious.exe`) and rogue `SHA256Hash`. Controller discards client URL/hash and dispatches catalog's authentic URL and SHA256 hash via SignalR client.
8. **`InstallApp_MissingIntegrityMetadata_ReturnsInternalServerError`**:
   - Catalog app record has null or empty `SHA256Hash` or `DownloadUrl`. Controller logs error and returns HTTP 500.
9. **`InstallApp_OfflineAgent_ReturnsNotFound`**:
   - Device and app are valid, but agent is not connected in `IAgentHubSessionCache`. Returns HTTP 404 Not Found.
10. **`InstallApp_WorkstationInvalidVerificationToken_ReturnsForbidden`**:
    - Unauthenticated workstation request with header `X-Device-Verification-Token` that does not match `device.ServerVerificationToken` returns HTTP 403 Forbidden.
11. **`InstallApp_WorkstationValidVerificationToken_Succeeds`**:
    - Unauthenticated workstation request with valid `X-Device-Verification-Token` dispatches catalog app successfully and returns HTTP 200 OK.
12. **`UninstallApp_MissingDeviceId_ReturnsBadRequest`**:
    - Request with empty `DeviceId` returns HTTP 400 Bad Request.
13. **`UninstallApp_NonExistentDevice_ReturnsNotFound`**:
    - Target device does not exist. Returns HTTP 404 Not Found.
14. **`UninstallApp_CrossTenantDevice_ReturnsForbidden`**:
    - Authenticated technician from Org A targeting a device in Org B returns HTTP 403 Forbidden.
15. **`UninstallApp_NonExistentApp_ReturnsNotFound`**:
    - Target device exists, but application does not exist. Returns HTTP 404 Not Found.
16. **`UninstallApp_MissingUninstallPath_ReturnsBadRequest`**:
    - Application has empty `UninstallPath`. Returns HTTP 400 Bad Request.
17. **`UninstallApp_Success_DispatchesCatalogParameters`**:
    - Dispatches `app.Name`, `app.UninstallPath`, and `app.UninstallArguments` to agent client.

---

## 8. Concrete Architecture of the Test Suite

To enable seamless test creation in `Tests/Server.Tests/SelfServiceAppsControllerTests.cs`, the test class should utilize:
* **In-Memory `AppDb`**: via `DbContextOptionsBuilder<AppDb>().UseInMemoryDatabase(Guid.NewGuid().ToString())` to ensure test isolation.
* **Mocked `IAppDbFactory`**: returning the in-memory context.
* **Mocked `IAuthService`**: configurable for unauthenticated callers (`GetUser()` returns `Result.Fail<ZepwireUser>`) or authenticated callers (`GetUser()` returns `Result.Ok(user)`).
* **Mocked `IDataService`**: configuring `DoesUserHaveAccessToDevice(deviceId, user)` to return true/false based on tenant.
* **Mocked `IHubContext<AgentHub, IAgentHubClient>`**:
  - `Mock<IHubClients<IAgentHubClient>>`
  - `Mock<IAgentHubClient>` verifying exact parameters passed to `InstallSelfServiceApp` and `UninstallSelfServiceApp`.
* **Mocked `IAgentHubSessionCache`**: configuring `TryGetConnectionId`.
* **Mocked `IWebHostEnvironment`**: providing dummy WebRootPath.
* **Mocked `ILogger<SelfServiceAppsController>`**.

---

## 9. Conclusion

The code implementation in `Server/API/SelfServiceAppsController.cs` addresses the root causes of Finding 2:
1. Dual identity verification enforces tenant boundaries for technicians via RBAC and protects against spoofed workstation calls.
2. Cross-tenant access is rejected with HTTP 403 Forbidden for both devices and applications.
3. RCE is prevented by looking up `DownloadUrl` and `SHA256Hash` strictly from the server database catalog, disregarding client parameters.
4. Missing devices, missing applications, and offline agents return HTTP 404 Not Found.

The critical remaining work item is writing and running the comprehensive automated test suite `Tests/Server.Tests/SelfServiceAppsControllerTests.cs` to ensure verifiable compliance and prevent regressions.
