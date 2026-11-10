# Handoff Report: Independent Empirical Verification of Findings 1 through 4

**Agent**: Explorer 1 (`teamwork_explorer`)  
**Working Directory**: `/Users/sam/Documents/zepwire/.agents/teamwork/explorer_1`  
**Target Milestone**: Independent Verification of Security Audit Findings 1, 2, 3, and 4  
**Date**: 2026-11-01  
**Handoff Type**: Hard (Task Complete)

---

## 1. Observation

Direct code observations from the active Zepwire repository:

### Finding 1: Unauthenticated Root Server Administrator Account Takeover
- **File**: `Server/API/LoginController.cs`
- **Lines 426–431**:
  ```csharp
  public class CompleteAdminPasswordSetupRequest
  {
      public string Email { get; set; } = string.Empty;
      public string SetupToken { get; set; } = string.Empty;
      public string NewPassword { get; set; } = string.Empty;
  }
  ```
- **Lines 433–465 & 488–490**:
  ```csharp
  [HttpPost("CompleteAdminPasswordSetup")]
  [EnableRateLimiting(PolicyNames.Login)]
  public async Task<IActionResult> CompleteAdminPasswordSetup([FromBody] CompleteAdminPasswordSetupRequest request)
  {
      if (string.IsNullOrWhiteSpace(request.Email) || string.IsNullOrWhiteSpace(request.NewPassword))
      {
          return BadRequest("Email and new password are required.");
      }

      var user = await _signInManager.UserManager.FindByEmailAsync(request.Email.Trim());
      if (user == null) return NotFound("User not found.");

      if (!user.IsServerAdminApproved)
      {
          return BadRequest("Account is awaiting approval by an existing Server Administrator.");
      }

      var token = request.SetupToken;
      if (string.IsNullOrWhiteSpace(token))
      {
          token = await _signInManager.UserManager.GeneratePasswordResetTokenAsync(user);
      }

      var resetResult = await _signInManager.UserManager.ResetPasswordAsync(user, token, request.NewPassword);
      if (!resetResult.Succeeded)
      {
          return BadRequest(string.Join(", ", resetResult.Errors.Select(e => e.Description)));
      }

      user.MustChangePasswordOnLogin = false;
      user.TempPassword = null;
      user.TempPasswordExpiresAt = null;
      await _signInManager.UserManager.UpdateAsync(user);
      ...
      await _signInManager.SignInAsync(user, isPersistent: false);
      return Ok(new { success = true, message = "Password updated successfully." });
  }
  ```
- **File `Shared/Entities/ZepwireUser.cs` Line 27**:
  ```csharp
  public bool IsServerAdminApproved { get; set; } = true;
  ```
- **File `Server/Program.cs` Lines 197–198**:
  ```csharp
  firstServerAdmin.IsRootServerAdmin = true;
  firstServerAdmin.IsServerAdminApproved = true;
  ```
- **File `Server/API/LoginController.cs` Line 158**:
  ```csharp
  IsServerAdminApproved = true,
  ```

### Finding 2: Unauthenticated Fleet-Wide Remote Code Execution (RCE) via Self-Service Apps
- **File**: `Server/API/SelfServiceAppsController.cs`
- **Lines 31–35**:
  ```csharp
  [ApiController]
  [Route("api/[controller]")]
  [IgnoreAntiforgeryToken]
  public class SelfServiceAppsController : ControllerBase
  ```
  (No class-level `[Authorize]` attribute).
- **Lines 263–296**:
  ```csharp
  [HttpPost("install")]
  public async Task<IActionResult> InstallApp([FromBody] SelfServiceInstallRequest request)
  {
      if (string.IsNullOrEmpty(request.DeviceId) || string.IsNullOrEmpty(request.DownloadUrl))
      {
          return BadRequest("DeviceId and DownloadUrl are required.");
      }
      ...
      var userRes = await _authService.GetUser();
      if (userRes.IsSuccess && !string.IsNullOrEmpty(userRes.Value.OrganizationID))
      {
          if (device.OrganizationID != userRes.Value.OrganizationID)
          {
              return Forbid();
          }
      }

      if (_agentSessionCache.TryGetConnectionId(request.DeviceId, out var connectionId))
      {
          var url = request.DownloadUrl;
          if (url.StartsWith("/"))
          {
              url = $"{Request.Scheme}://{Request.Host}{url}";
          }
          await _hubContext.Clients.Client(connectionId).InstallSelfServiceApp(request.Name, url, request.SHA256Hash);
          return Ok(new { Message = "Installation command sent to agent." });
      }
  ```
- **Lines 301–332**: `UninstallApp` has the identical missing authorization and bypass pattern.
- **File `Agent/Services/AgentHubConnection.cs` Lines 992–1197**:
  - Line 992: `public async Task InstallSelfServiceApp(string appName, string downloadUrl, string? expectedHash = null)`
  - Lines 1022–1051: Agent downloads file from caller-provided `downloadUrl`.
  - Lines 1060–1071: Agent computes SHA256 and compares it against caller-provided `expectedHash`.
  - Lines 1078–1197: Executed under elevated privileges:
    - Windows line 1089: `powershell.exe -ExecutionPolicy Bypass -NoProfile -NonInteractive -File "{tempPath}"` or direct `.exe` execution under SYSTEM (line 1095).
    - Linux lines 1127, 1139: `sudo dpkg -i "{tempPath}"` or `sh "{tempPath}"`.
    - macOS lines 1168, 1174, 1180: `sudo installer -pkg "{tempPath}" -target /` or `hdiutil attach` or `sh "{tempPath}"`.

### Finding 3: Unauthenticated Command Execution on Agents via SignalR ViewerHub
- **File**: `Server/Hubs/ViewerHub.cs`
- **Lines 17–19**:
  ```csharp
  [ServiceFilter(typeof(ViewerAuthorizationFilter))]
  public class ViewerHub : Hub<IViewerHubClient>
  ```
  (No `[Authorize]` attribute on class or hub methods).
- **File `Server/Filters/ViewerAuthorizationFilter.cs` Lines 7–11**:
  ```csharp
  internal class ViewerAuthorizationFilter(
      IOtpProvider _otpProvider,
      IRemoteControlSessionCache _sessionCache): IAsyncAuthorizationFilter
  ```
  (Implements `IAsyncAuthorizationFilter`, an ASP.NET Core MVC action filter completely ignored by SignalR hub dispatchers).
- **File `Server/Hubs/ViewerHub.cs` Lines 126–177**:
  ```csharp
  public async Task ExecuteCommandOnAgent(string deviceId, ScriptingShell shell, string command, bool runAsSystem = true)
  {
      var userId = Context.User?.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value;
      if (!string.IsNullOrWhiteSpace(userId))
      {
          var userResult = await _dataService.GetUserById(userId);
          if (userResult.IsSuccess && userResult.Value.IsL1Technician)
          {
              ...
              return;
          }

          if (!_dataService.DoesUserHaveAccessToDevice(deviceId, userId))
          {
              ...
              return;
          }
      }
      ...
      await Groups.AddToGroupAsync(Context.ConnectionId, $"device-terminal-{deviceId}");

      await _agentHub.Clients.Client(connectionId).ExecuteCommand(
          shell,
          command,
          authTokenForUploadingResults,
          senderUsername,
          Context.ConnectionId,
          runAsSystem);
  }
  ```

### Finding 4: Inverted Verification Token Logic Enabling Device Hijacking
- **File**: `Server/Hubs/AgentHub.cs`
- **Lines 320–353**:
  ```csharp
  public async Task<DeviceRegistrationResult> DeviceCameOnline(DeviceClientDto device, string verificationToken = "")
  {
      ...
      var existingDevice = await db.Devices.FindAsync(device.ID);
      if (existingDevice != null)
      {
          if (!string.IsNullOrEmpty(existingDevice.OrganizationID) && 
              !string.IsNullOrEmpty(device.OrganizationID) && 
              existingDevice.OrganizationID != device.OrganizationID)
          {
              return new DeviceRegistrationResult { IsSuccess = false, Reason = "Organization mismatch." };
          }

          if (string.IsNullOrEmpty(existingDevice.ServerVerificationToken) || 
              (!string.IsNullOrEmpty(verificationToken) && existingDevice.ServerVerificationToken != verificationToken))
          {
              _logger.LogInformation("Updating ServerVerificationToken for device {DeviceId}.", device.ID);
              existingDevice.ServerVerificationToken = verificationToken;
              await db.SaveChangesAsync();
          }
      }
      ...
      var result = await _dataService.AddOrUpdateDevice(device);
      _serviceSessionCache.AddOrUpdateByConnectionId(Context.ConnectionId, Device);
  ```
- **Lines 1043–1048**: In contrast, `SetServerVerificationToken` prevents overwrite:
  ```csharp
  if (dev != null && !string.IsNullOrEmpty(dev.ServerVerificationToken))
  {
      _logger.LogWarning("Attempt to overwrite existing verification token for device {DeviceId}.", Device.ID);
      return;
  }
  ```

---

## 2. Logic Chain

1. **Finding 1 (Account Takeover)**:
   - *Observation*: `CompleteAdminPasswordSetup` is an unauthenticated POST endpoint. `request.SetupToken` is optional (lines 437–440).
   - *Observation*: For any existing root server admin or approved admin, `user.IsServerAdminApproved` is `true` by default (`ZepwireUser.cs:27`, `Program.cs:198`).
   - *Observation*: If `SetupToken` is empty, lines 450–454 invoke `GeneratePasswordResetTokenAsync(user)`, which creates a valid ASP.NET Identity token on the server.
   - *Observation*: Line 456 resets the password with this server-generated token to `request.NewPassword`.
   - *Observation*: Line 488 calls `SignInAsync(user, isPersistent: false)`, logging the caller in immediately and bypassing 2FA.
   - *Conclusion*: An unauthenticated attacker who knows an admin's email can overwrite the admin's password and log in with full root privileges.

2. **Finding 2 (RCE via Self-Service Apps)**:
   - *Observation*: `SelfServiceAppsController` has no class `[Authorize]`, and `InstallApp`/`UninstallApp` have no authorization attributes or filters (lines 31–35, 263–332).
   - *Observation*: The organization check is guarded by `if (userRes.IsSuccess && !string.IsNullOrEmpty(userRes.Value.OrganizationID))`. For unauthenticated callers, `userRes.IsSuccess` is `false`, bypassing the check entirely (lines 278–285).
   - *Observation*: `request.DownloadUrl` and `request.SHA256Hash` are taken directly from the caller's JSON payload (lines 15–21).
   - *Observation*: The agent downloads the binary from `downloadUrl`, verifies it against `expectedHash` (both attacker-supplied), and executes it as `SYSTEM`/`root` using `powershell.exe -ExecutionPolicy Bypass -File`, `sudo dpkg -i`, or `sudo installer` (lines 1022–1197).
   - *Conclusion*: An unauthenticated attacker can execute arbitrary code with elevated root/SYSTEM privileges across any online agent in the fleet.

3. **Finding 3 (Unauthenticated Agent Commands via ViewerHub)**:
   - *Observation*: `ViewerHub` is decorated with `[ServiceFilter(typeof(ViewerAuthorizationFilter))]`, but `ViewerAuthorizationFilter` implements `IAsyncAuthorizationFilter`. In ASP.NET Core, MVC filters are never executed on SignalR hubs (lines 17–19).
   - *Observation*: In `ExecuteCommandOnAgent`, the caller's user identity is extracted via `var userId = Context.User?.FindFirst(ClaimTypes.NameIdentifier)?.Value;`. If unauthenticated, `userId` is `null` (line 128).
   - *Observation*: The access check is guarded by `if (!string.IsNullOrWhiteSpace(userId))`. When `userId` is null, all permissions checks and L1 technician restrictions are completely bypassed (lines 129–147).
   - *Observation*: The command is dispatched to the agent with `runAsSystem = true` or queued in the database if offline (lines 156, 170–176). The caller is added to the terminal group (line 168) and receives the output stream.
   - *Conclusion*: Any unauthenticated remote client can connect to the SignalR hub and execute arbitrary commands as SYSTEM/root on any online or offline device.

4. **Finding 4 (Device Hijacking via Inverted Verification Token)**:
   - *Observation*: In `AgentHub.DeviceCameOnline`, lines 345–351 update the database token when `(!string.IsNullOrEmpty(verificationToken) && existingDevice.ServerVerificationToken != verificationToken)`.
   - *Observation*: When an existing device already has an established token, an attacker presenting a different token satisfies `existingDevice.ServerVerificationToken != verificationToken`.
   - *Observation*: Rather than rejecting the registration, the server overwrites the legitimate token with the attacker's token and binds the target device's connection ID to the attacker (line 376).
   - *Observation*: If the attacker omits `device.OrganizationID`, the tenant isolation check `!string.IsNullOrEmpty(device.OrganizationID)` evaluates to false and is bypassed (lines 336–339).
   - *Conclusion*: An attacker can hijack any device's session, intercepting commands and remote control streams, and lock out the legitimate endpoint.

---

## 3. Caveats

- **Scope Limitation**: This report covers Findings 1, 2, 3, and 4 only. Findings 5 through 11 are under parallel investigation by Explorer 2.
- **Source Code Invariance**: No production source code files were modified during this investigation, adhering strictly to the read-only mandate.
- **Exploitation Context**: Verification was conducted via static code analysis, control-flow tracing, and framework pipeline behavior validation without running destructive live exploits against production infrastructure.

---

## 4. Conclusion

All 4 target findings are **CONFIRMED** as valid, highly critical security vulnerabilities:
- **Finding 1** (Critical, CVSS 9.8): Confirmed unauthenticated backdoor in `Server/API/LoginController.cs:433-490`.
- **Finding 2** (Critical, CVSS 9.8): Confirmed unauthenticated fleet-wide RCE in `Server/API/SelfServiceAppsController.cs:263-332` and `Agent/Services/AgentHubConnection.cs:992-1200`.
- **Finding 3** (Critical, CVSS 9.8): Confirmed unauthenticated command execution via SignalR in `Server/Hubs/ViewerHub.cs:17-19, 126-177`.
- **Finding 4** (High, CVSS 8.5): Confirmed device hijacking via inverted verification token logic in `Server/Hubs/AgentHub.cs:345-351`.

The detailed analysis report is available at:
`/Users/sam/Documents/zepwire/.agents/teamwork/explorer_1/analysis.md`

---

## 5. Verification Method

To independently verify these findings:

1. **Inspect Code Locations**:
   - `LoginController.cs`: View lines 426–490 to verify `SetupToken` generation and unconditional `SignInAsync`.
   - `SelfServiceAppsController.cs`: View lines 31–35 and lines 263–332 to verify missing `[Authorize]` and `userRes.IsSuccess` organization bypass.
   - `AgentHubConnection.cs`: View lines 992–1200 to verify agent download, caller-provided SHA256 check, and elevated script execution.
   - `ViewerHub.cs`: View lines 17–19 and lines 126–177 to verify `[ServiceFilter(typeof(ViewerAuthorizationFilter))]` on SignalR hub and `if (!string.IsNullOrWhiteSpace(userId))` bypass.
   - `AgentHub.cs`: View lines 345–351 to verify `existingDevice.ServerVerificationToken != verificationToken` token overwrite logic.

2. **Run Test Suite**:
   Execute the project tests to verify the baseline build:
   ```bash
   DOTNET_CLI_HOME=/tmp dotnet test Tests/Server.Tests/Server.Tests.csproj --no-build
   DOTNET_CLI_HOME=/tmp dotnet test Tests/Shared.Tests/Shared.Tests.csproj --no-build
   ```

3. **Invalidation Conditions**:
   - Finding 1 would be invalidated if `SetupToken` were strictly enforced and verified against stored tokens, and automatic token generation was removed.
   - Finding 2 would be invalidated if `[Authorize]` or `[ServiceFilter(typeof(ApiAuthorizationFilter))]` were enforced on `InstallApp`/`UninstallApp`, and if URLs/hashes were strictly pulled from database application catalog records.
   - Finding 3 would be invalidated if `[Authorize]` or an `IHubFilter` were applied to `ViewerHub`, and if `ExecuteCommandOnAgent` rejected null/empty `userId`.
   - Finding 4 would be invalidated if `DeviceCameOnline` rejected connections where `existingDevice.ServerVerificationToken != verificationToken`.
