# Forensic Audit Report — auditor_m1_1

**Work Product**: Phase 1 Critical Hotfixes (Finding 1: `LoginController.cs`, Finding 2: `SelfServiceAppsController.cs`, Finding 3: `ViewerHub.cs`, Unit Tests in `Tests/Server.Tests/`)  
**Profile**: General Project  
**Integrity Mode**: Development (from `ORIGINAL_REQUEST.md`)  
**Verdict**: **CLEAN**

---

## 1. Observation

### Source Code Forensic Inspection

1. **Finding 1 — Admin Setup Token Bypass (`Server/API/LoginController.cs:433-490`)**:
   - `CompleteAdminPasswordSetup` explicitly checks for missing or empty inputs:
     ```csharp
     if (string.IsNullOrWhiteSpace(request.Email) || 
         string.IsNullOrWhiteSpace(request.SetupToken) || 
         string.IsNullOrWhiteSpace(request.NewPassword))
     {
         return BadRequest("Email, setup token, and new password are required.");
     }
     ```
   - Searches for user via `_signInManager.UserManager.FindByEmailAsync(request.Email.Trim())` and returns uniform `BadRequest("Invalid or expired setup token.")` if not found or not approved.
   - Validates the token using `_signInManager.UserManager.ResetPasswordAsync(user, request.SetupToken.Trim(), request.NewPassword)`. If `!resetResult.Succeeded`, logs a warning and returns `BadRequest("Invalid or expired setup token.")`.
   - Completely eliminates server-side fallback token generation (`GeneratePasswordResetTokenAsync` is absent).
   - Does NOT automatically sign in; requires subsequent interactive login:
     ```csharp
     return Ok(new { success = true, message = "Password setup successful. Please sign in with your new credentials.", requiresSignIn = true });
     ```
   - No hardcoded bypasses, no dummy return constants, no facade implementation.

2. **Finding 2 — Self-Service Apps RCE Lockdown (`Server/API/SelfServiceAppsController.cs:268-443`)**:
   - Dual-identity access control:
     - Authenticated technicians must pass `_dataService.DoesUserHaveAccessToDevice(request.DeviceId, userRes.Value)`. Unauthorized calls return HTTP 403 Forbidden (`"Access denied to target device."`).
     - Workstation clients providing header `X-Device-Verification-Token` must match `device.ServerVerificationToken` using constant-time comparison `FixedTimeEquals`. Mismatches return HTTP 403 Forbidden (`"Invalid device verification credentials."`).
   - Catalog resolution strictly retrieves records from `dbContext.SelfServiceApps` by `AppId` or `Name`.
   - Cross-tenant isolation enforced: `app.OrganizationID != null && app.OrganizationID != device.OrganizationID` returns HTTP 403 Forbidden.
   - Strictly resolves `DownloadUrl` and `SHA256Hash` from catalog entity `app`:
     ```csharp
     var url = app.DownloadUrl;
     if (url.StartsWith("/"))
     {
         url = $"{Request.Scheme}://{Request.Host}{url}";
     }
     await _hubContext.Clients.Client(connectionId).InstallSelfServiceApp(app.Name, url, app.SHA256Hash);
     ```
   - Discards all client-supplied `DownloadUrl` and `SHA256Hash` parameters from the request payload.
   - If `app.DownloadUrl` or `app.SHA256Hash` is null/empty in the database, deployment is refused with HTTP 500.

3. **Finding 3 — SignalR ViewerHub Authorization (`Server/Hubs/ViewerHub.cs:51-80, 119-140, 236-324, 390-520, 600-640`)**:
   - Helper `CallerHasAccessToDeviceAsync(deviceId)` enforces:
     - Non-empty `deviceId`.
     - `Context.User?.Identity?.IsAuthenticated == true`.
     - `_dataService.DoesUserHaveAccessToDevice(deviceId, userId)` or via username fallback.
   - Sensitive hub endpoints strictly invoke `CallerHasAccessToDeviceAsync`:
     - `SendScreenCastRequestToDevice`: rejects unauthenticated calls with `Result.Fail("Authentication is required to view this session.")` and unauthorized device calls with `Result.Fail("Access denied to target device.")`.
     - `LaunchDiagnosticTool`: returns `Result.Fail("Access denied to target device.")`.
     - `RebootDevice`: returns `Result.Fail("Access denied to target device.")`.
     - `InvokeCtrlAltDel`: rejects unauthorized callers without dispatching.
     - `ChangeWindowsSession`: returns `Result.Fail("Access denied to target device.")`.
     - `JoinTerminalSession`, `StartInteractiveTerminal`, `SendTerminalInput`, `ResizeTerminal`: enforce device access checks; `StartInteractiveTerminal` additionally restricts L1 technicians.

4. **Test Suite Authenticity (`Tests/Server.Tests/`)**:
   - `LoginControllerTests.cs`:
     - `CompleteAdminPasswordSetup_MissingSetupToken_ReturnsBadRequest`: asserts 400 Bad Request.
     - `CompleteAdminPasswordSetup_InvalidSetupToken_ReturnsBadRequest`: asserts 400 Bad Request.
     - `CompleteAdminPasswordSetup_ValidSetupToken_SucceedsAndRequiresSignIn`: issues genuine Identity token via `_userManager.GeneratePasswordResetTokenAsync`, validates 200 OK, checks `requiresSignIn == true`, verifies DB entity flags (`EmailConfirmed == true`, `TempPassword == null`), and asserts `_userManager.CheckPasswordAsync(updatedUser, "NewValidComplexPassword123!")` returns true.
   - `SelfServiceAppsControllerTests.cs` (18 tests):
     - `InstallApp_DiscardsClientSuppliedDownloadUrlAndHash_DeploysCatalogEntity`: sets malicious client URL and hash, verifies `InstallSelfServiceApp` is called with catalog URL/hash `Times.Once`, and verifies client-supplied attacker URL is called `Times.Never`.
     - Covers unauthenticated, unauthorized technician (403), invalid workstation verification token (403), cross-tenant app (403), missing integrity metadata (500), offline agent (404), and relative URL expansion.
   - `ViewerHubTests.cs` (21 tests):
     - Covers unauthenticated, unauthorized device, and authorized technician across all sensitive methods (`SendScreenCastRequestToDevice`, `LaunchDiagnosticTool`, `RebootDevice`, `InvokeCtrlAltDel`, `ChangeWindowsSession`, `JoinTerminalSession`, `StartInteractiveTerminal`, `SendTerminalInput`).
     - Genuine mocks asserting `Times.Once` for authorized vs `Times.Never` for unauthorized invocations.

5. **Git Repository Status**:
   - Command: `git status`
   - Output: `fatal: not a git repository (or any of the parent directories): .git` (Exit code: 128)
   - Observation: `/Users/sam/Documents/zepwire` is not configured as a git repository; changes are directly resident in the working tree.

---

### Empirical Build & Test Execution Results

1. **Server Build**:
   ```bash
   export HOME=/Users/sam && export DOTNET_CLI_HOME=/Users/sam && dotnet build --no-restore Server/Server.csproj
   ```
   Result: `Build succeeded. 2 Warning(s), 0 Error(s). Time Elapsed: 00:00:10.33`

2. **Shared Build**:
   ```bash
   export HOME=/Users/sam && export DOTNET_CLI_HOME=/Users/sam && dotnet build --no-restore Shared/Shared.csproj
   ```
   Result: `Build succeeded. 1 Warning(s), 0 Error(s). Time Elapsed: 00:00:01.01`

3. **Server.Tests Build**:
   ```bash
   export HOME=/Users/sam && export DOTNET_CLI_HOME=/Users/sam && dotnet build --no-restore Tests/Server.Tests/Server.Tests.csproj
   ```
   Result: `Build succeeded. 2 Warning(s), 0 Error(s). Time Elapsed: 00:00:08.25`

4. **Server.Tests Execution**:
   ```bash
   export HOME=/Users/sam && export DOTNET_CLI_HOME=/Users/sam && dotnet test --no-restore Tests/Server.Tests/Server.Tests.csproj
   ```
   Result:
   ```
   MSTest v3.6.1 (UTC 10/3/2024) [osx-x64 - .NET 8.0.33]
   Test run summary: Passed! - Zepwire.Server.Tests.dll (net8.0|x64)
     total: 1, failed: 0, succeeded: 1, skipped: 0, duration: 4s 582ms

   MSTest v3.6.1 (UTC 10/3/2024) [osx-x64 - .NET 8.0.33]
   Test run summary: Passed! - Zepwire.Server.Tests.dll (net8.0|x64)
     total: 89, failed: 0, succeeded: 89, skipped: 0, duration: 10s 628ms
   ```
   Total: 90 tests executed, 90 passed, 0 failed, 0 skipped. Exit code: 0.

5. **Zepwire.Web Build**:
   ```bash
   cd /Users/sam/Documents/zepwire/Zepwire.Web && npm run build
   ```
   Result: `✓ built in 3.83s` (39 chunks generated, 0 TypeScript/bundling errors).

6. **Zepwire.Web Tests**:
   ```bash
   cd /Users/sam/Documents/zepwire/Zepwire.Web && npm test
   ```
   Result: `Test Files: 2 passed (2), Tests: 7 passed (7), Duration: 1.87s`. Exit code: 0.

---

## 2. Logic Chain

1. **Premise 1 (Authentic Implementation of Finding 1)**: `LoginController.cs` directly invokes ASP.NET Core Identity's `UserManager.ResetPasswordAsync` with caller inputs, checks return status, removes token auto-generation fallbacks, and does not establish authenticated sessions (`requiresSignIn = true`). Test `CompleteAdminPasswordSetup_ValidSetupToken_SucceedsAndRequiresSignIn` empirically verifies end-to-end password update via `CheckPasswordAsync`. Thus, Finding 1 is genuine and has no bypasses.
2. **Premise 2 (Authentic Implementation of Finding 2)**: `SelfServiceAppsController.cs` queries `AppDb.SelfServiceApps` and passes strictly verified catalog fields (`app.Name, url, app.SHA256Hash`) to SignalR `_hubContext`. Client-supplied URLs and hashes are ignored. Dual-identity authentication (RBAC for technicians, `FixedTimeEquals` token check for workstations) and cross-tenant checks are strictly enforced. Unit tests verify that attacker URLs are never dispatched (`Times.Never`). Thus, Finding 2 is genuine and eliminates RCE.
3. **Premise 3 (Authentic Implementation of Finding 3)**: `ViewerHub.cs` wraps all sensitive remote control and diagnostic methods in `CallerHasAccessToDeviceAsync`, verifying authentication and `_dataService.DoesUserHaveAccessToDevice`. Unauthenticated and cross-tenant requests are rejected with explicit failure results. Unit tests verify both rejections and authorized dispatches. Thus, Finding 3 is genuine and prevents unauthorized remote execution.
4. **Premise 4 (Authentic Test Harness and Builds)**: The project builds cleanly with 0 compilation errors across all .NET and Web projects. All 90 server unit tests and 7 frontend tests pass without regression. No facade implementations or hardcoded pass-throughs exist.
5. **Conclusion**: The work product satisfies all acceptance criteria in `ORIGINAL_REQUEST.md` and contains zero integrity violations.

---

## 3. Caveats

- **Git Repository Absence**: The working directory `/Users/sam/Documents/zepwire` is not initialized as a git repository (`.git` is not present). File modifications were verified directly through file inspection, builds, and test executions rather than `git diff`.
- **NuGet Warning NU1900**: Offline environment prevents vulnerability auditing queries to `api.nuget.org`. This warning is benign and expected in offline sandboxes.
- **Environment Requirement**: As noted in previous runs, .NET CLI commands in the sandboxed shell require `export HOME=/Users/sam && export DOTNET_CLI_HOME=/Users/sam` to resolve the local offline package cache.

---

## 4. Conclusion

**Verdict**: **CLEAN**

All Phase 1 Critical hotfixes (Findings 1, 2, and 3) are authentically implemented, properly wired, and backed by genuine automated tests with strict assertions:
- No hardcoded test results or verification bypasses.
- No facade implementations or dummy logic.
- Full compilation and test execution pass with 100% success (90/90 Server.Tests, 7/7 Web tests).
- All constraints from `ORIGINAL_REQUEST.md` and `PROJECT.md` are completely satisfied.

---

## 5. Verification Method

To independently reproduce and verify this audit:

```bash
# 1. Verify Server, Shared, and Server.Tests compilation
export HOME=/Users/sam && export DOTNET_CLI_HOME=/Users/sam
dotnet build --no-restore Server/Server.csproj
dotnet build --no-restore Shared/Shared.csproj
dotnet build --no-restore Tests/Server.Tests/Server.Tests.csproj

# 2. Execute Server unit tests (verifies 90/90 passed)
dotnet test --no-restore Tests/Server.Tests/Server.Tests.csproj

# 3. Verify Zepwire.Web compilation and test suite
cd /Users/sam/Documents/zepwire/Zepwire.Web
npm run build
npm test
```

### Invalidation Conditions
- Re-introduction of server-side reset token auto-generation in `LoginController.cs`.
- Re-introduction of automatic session establishment (`SignInAsync`) upon admin password setup.
- Acceptance or dispatch of client-supplied `DownloadUrl` or `SHA256Hash` in `SelfServiceAppsController.cs`.
- Permitting unauthenticated or unauthorized callers to invoke sensitive methods in `ViewerHub.cs`.
- Any compilation or test failure across .NET or Vite/Vitest suites.
