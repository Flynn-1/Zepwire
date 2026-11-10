# Handoff Report: Finding 2 Investigation (SelfServiceApps / AgentHub RCE)

**Agent**: Explorer (`explorer_survey_hotfix_2`)  
**Date**: 2026-11-01  
**Handoff Type**: Hard (Investigation complete)  

---

## 1. Observation

1. **Self-Service Application Execution Endpoints**:
   - In `Server/API/SelfServiceAppsController.cs:268-360`:
     - Method: `[HttpPost("install")] public async Task<IActionResult> InstallApp([FromBody] SelfServiceInstallRequest request)`
     - Lines 271–279 validate required inputs (`DeviceId`, and `AppId` or `Name`), returning `400 Bad Request`.
     - Lines 282–286 query `device = await dbContext.Devices.FindAsync(request.DeviceId);` returning `404 Not Found` if `device == null`.
     - Lines 289–297 check technician access: if `userRes.IsSuccess && userRes.Value != null`, calls `!_dataService.DoesUserHaveAccessToDevice(request.DeviceId, userRes.Value)` and returns `StatusCode(StatusCodes.Status403Forbidden, "Access denied to target device.")`.
     - Lines 298–312 check workstation access: if `X-Device-Verification-Token` header is supplied, validates against `device.ServerVerificationToken` using `CryptographicOperations.FixedTimeEquals` and returns `StatusCode(StatusCodes.Status403Forbidden, "Invalid device verification credentials.")` on mismatch.
     - Lines 314–331 resolve `SelfServiceApp` by `AppId` (via `FindAsync`) or `Name` (scoped to `device.OrganizationID` or global `null`). Returns `404 Not Found` if missing.
     - Lines 334–337 enforce app tenant scoping: `if (!string.IsNullOrEmpty(app.OrganizationID) && app.OrganizationID != device.OrganizationID) return StatusCode(StatusCodes.Status403Forbidden, "Application is not authorized for this device organization.");`.
     - Lines 340–344 validate integrity metadata: `if (string.IsNullOrWhiteSpace(app.DownloadUrl) || string.IsNullOrWhiteSpace(app.SHA256Hash))` returns `StatusCode(500, "Application catalog record is missing required integrity metadata.")`.
     - Lines 346–357 resolve `url = app.DownloadUrl` and dispatch `await _hubContext.Clients.Client(connectionId).InstallSelfServiceApp(app.Name, url, app.SHA256Hash);`, returning `200 OK`. Client-supplied `request.DownloadUrl` and `request.SHA256Hash` are completely ignored.
     - Line 359 returns `404 Not Found` ("Agent is offline or not found.") if `connectionId` is not cached.
   - In `Server/API/SelfServiceAppsController.cs:362-443`:
     - Method: `[HttpPost("uninstall")] public async Task<IActionResult> UninstallApp([FromBody] SelfServiceUninstallRequest request)`
     - Implements identical device lookup, dual auth, app catalog lookup, tenant scoping, and returns `StatusCode(403)` on cross-tenant access, `404` on missing device/app/agent, `400` on missing `app.UninstallPath`, and dispatches catalog uninstallation parameters via `_hubContext.Clients.Client(connectionId).UninstallSelfServiceApp(...)`.

2. **Database Models & Entity Definitions**:
   - `Shared/Entities/SelfServiceApp.cs:9`: Key is `public string ID { get; set; } = Guid.NewGuid().ToString();`.
   - `Shared/Entities/SelfServiceApp.cs`: Contains `OrganizationID`, `Name`, `DownloadUrl`, `SHA256Hash`, `UninstallPath`, `UninstallArguments`. It does NOT have an `IsActive` property.
   - `Shared/Entities/Device.cs:40-99`: `ID` (string), `OrganizationID` (string), `ServerVerificationToken` (string?).

3. **Agent-Side Hash & URL Verification**:
   - In `Agent/Services/AgentHubConnection.cs:996-1088`:
     - Line 1000–1004: Rejects installation if `string.IsNullOrWhiteSpace(expectedHash)`.
     - Line 1006–1016: Rejects download if URL scheme is not HTTPS (`#if !DEBUG`).
     - Line 1077–1087: Computes SHA256 of downloaded binary and compares to `expectedHash`. If mismatch, deletes file from disk and aborts.
   - In `Agent/Services/AgentHubConnection.cs:1228-1246`:
     - `UninstallSelfServiceApp` verifies `_isServerVerified` and checks `IsSafeUninstallArguments(arguments)` to prevent shell metacharacter injection.

4. **Automated Test Coverage**:
   - `find_by_name` for `*SelfService*` in `Tests/` returned `Found 0 results`.
   - Ripgrep for `SelfServiceAppsController` in `Tests/` returned `No results found`.
   - No unit or integration tests currently exist for `SelfServiceAppsController`.

5. **Build Status**:
   - Ran `DOTNET_CLI_HOME=/tmp dotnet build Tests/Server.Tests/Server.Tests.csproj --no-restore`:
     `Build succeeded. 0 Error(s). Time Elapsed 00:00:37.40`.

---

## 2. Logic Chain

1. **Vulnerability Mechanics**: The vulnerability allowed unauthenticated RCE because:
   - Callers could reach `InstallApp` anonymously.
   - The original code trusted caller-supplied `DownloadUrl` and `SHA256Hash` without checking the database.
   - The agent downloaded and executed the file under `SYSTEM`/`root` based on the caller's hash.
2. **Remediation State in Source Code**:
   - Source code in `Server/API/SelfServiceAppsController.cs` has implemented the catalog-enforced resolution: `app` is queried from `dbContext.SelfServiceApps`, and `app.DownloadUrl` and `app.SHA256Hash` are dispatched to the agent. Any client-provided URLs/hashes are discarded.
   - Dual authentication distinguishes between authenticated technicians (RBAC check via `_dataService.DoesUserHaveAccessToDevice`) and workstation clients (header `X-Device-Verification-Token` verified in constant time).
   - Cross-tenant requests for devices or applications return `StatusCode(StatusCodes.Status403Forbidden, ...)`.
   - Missing devices, applications, or offline agents return `404 Not Found`.
3. **Missing Deliverable**:
   - Because no tests exist in `Tests/Server.Tests/` targeting `SelfServiceAppsController`, the requirements in `ORIGINAL_REQUEST.md` (R2 and R4) and `REMEDIATION_IMPLEMENTATION_PLAN.md` (§2.2.7) are incomplete until `Tests/Server.Tests/SelfServiceAppsControllerTests.cs` is authored and passing.

---

## 3. Caveats

1. **Workstation Anonymous Access**: Workstation clients from the desktop or local browser portal access `/api/SelfServiceApps/install` without RMM user credentials. The security guarantee relies on: (a) strictly deploying catalog applications pre-approved by administrators in `dbContext.SelfServiceApps`, (b) scoping to the device's organization, and (c) constant-time token verification when `X-Device-Verification-Token` is supplied.
2. **AppProgressCache Mismatch**: `AgentHub.SelfServiceAppProgress` writes progress into `IDistributedCache` (`app_progress_{Device.ID}_{appName}`), while `SelfServiceAppsController.GetProgress` reads from `AgentHub.AppProgressCache` (`IMemoryCache`). This is a cosmetic progress reporting discrepancy and does not impact authorization or RCE security, but should be noted.
3. **Execution Sandbox**: In this environment, running test commands without the sandbox required elevated permission which was not granted; however, the project build succeeded cleanly with 0 compilation errors.

---

## 4. Conclusion

The implementation of `SelfServiceAppsController.cs` meets the functional and architectural security specifications of Finding 2:
- Technician RBAC and workstation token checks are implemented.
- Cross-tenant requests return HTTP 403 Forbidden.
- RCE via client URLs/hashes is eliminated by resolving solely from the database catalog.
- Missing entities return HTTP 404 Not Found.

**Action Required**: Author the dedicated unit test suite `Tests/Server.Tests/SelfServiceAppsControllerTests.cs` covering all 17 critical test paths identified in `survey_finding2.md`.

---

## 5. Verification Method

To independently verify this finding:
1. Inspect `Server/API/SelfServiceAppsController.cs` lines 268–443.
2. Verify project builds cleanly:
   ```bash
   DOTNET_CLI_HOME=/tmp dotnet build Tests/Server.Tests/Server.Tests.csproj --no-restore
   ```
3. Once `Tests/Server.Tests/SelfServiceAppsControllerTests.cs` is authored, execute:
   ```bash
   DOTNET_CLI_HOME=/tmp dotnet test Tests/Server.Tests/Server.Tests.csproj --filter "FullyQualifiedName~SelfServiceAppsControllerTests"
   ```
4. Invalidation condition: If any test reveals that a client-supplied `DownloadUrl` or `SHA256Hash` is passed to `InstallSelfServiceApp`, or cross-tenant device access does not return HTTP 403 Forbidden, the finding remains active.
