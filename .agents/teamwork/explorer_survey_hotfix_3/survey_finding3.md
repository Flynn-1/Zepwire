# Finding 3 Exploration & Verification Survey Report

**Date**: 2026-11-02  
**Agent**: explorer_survey_hotfix_3  
**Target Subject**: Finding 3 — ViewerHub Command Execution & Screencast Authorization Vulnerability & Verification Infrastructure  
**Authoritative References**:
- `.agents/teamwork/ORIGINAL_REQUEST.md` (Finding 3 & Build/Verification criteria)
- `REMEDIATION_IMPLEMENTATION_PLAN.md` (§2.3, §6.2, §8)
- `SECURITY_VERIFICATION_REPORT.md` (Finding 3 empirical verification)

---

## Executive Summary

This report delivers a comprehensive technical survey of **Finding 3** (`ViewerHub` authorization bypasses across screencast and remote management invocations) as well as the build, test, and verification infrastructure across the Zepwire solution.

### Core Discoveries
1. **Critical Architectural Flaw in Hub Decoration**:  
   `ViewerHub` is decorated with `[ServiceFilter(typeof(ViewerAuthorizationFilter))]` (`Server/Hubs/ViewerHub.cs:28`). However, `ViewerAuthorizationFilter` implements `Microsoft.AspNetCore.Mvc.Filters.IAsyncAuthorizationFilter`. In ASP.NET Core, **MVC action/authorization filters NEVER execute on SignalR hub invocations**. Because `ViewerHub` lacks `[Authorize]` and no SignalR `IHubFilter` is configured in `Program.cs`, any caller can establish an active WebSocket/SSE connection to `/hubs/viewer` anonymously.

2. **Severe Screencast Authorization Bypasses (`SendScreenCastRequestToDevice`)**:  
   - **Unattended Sessions**: Evaluates session existence and `FixedTimeEquals(session.AccessKey, accessKey)`. It **never checks** caller authentication, caller identity, or device authorization (`DoesUserHaveAccessToDevice`). Any caller possessing a session ID and access key (e.g. leaked from browser history or logs) can view and control the target device screen without an active tenant account.
   - **Attended Sessions**: If `Context.User?.Identity?.IsAuthenticated == true`, the code **completely skips** the `accessKey` / PIN validation (`lines 557-568`) and **never calls** `DoesUserHaveAccessToDevice`. Any authenticated technician in Tenant A can join an attended support session on a device in Tenant B without knowing the user's PIN and without having permission for that device.
   - **OTP Disconnect**: Although `RemoteControlController` issues 6-digit OTPs via `IOtpProvider` for remote control, `SendScreenCastRequestToDevice` never validates OTPs against `IOtpProvider`.

3. **Inconsistent Remote Management & Diagnostic Method Authorization**:  
   - `ExecuteCommandOnAgent` (line 126): Validates `IsAuthenticated`, user existence, L1 restrictions, and `DoesUserHaveAccessToDevice`, returning errors via `Clients.Client(Context.ConnectionId).TerminalOutput`.
   - `JoinTerminalSession` (line 192): Validates `IsAuthenticated` and `DoesUserHaveAccessToDevice`, but silently returns `Task.CompletedTask` on failure with no error reported to caller.
   - `StartInteractiveTerminal` (line 218), `StopInteractiveTerminal` (line 246), `SendTerminalInput` (line 262), `ResizeTerminal` (line 273): Silently return if unauthenticated or unauthorized.
   - `LaunchDiagnosticTool` (line 349), `RebootDevice` (line 414), `InvokeCtrlAltDel` (line 449): **Do NOT check caller authentication or `DoesUserHaveAccessToDevice` at all**. They rely solely on `SessionInfo` cached in connection memory.
   - `UninstallAgents` (line 792): Validates `userId` and `DoesUserHaveAccessToDevice` per device.

4. **Testing & Verification Landscape**:  
   - **Shared Project**: `dotnet build Shared/Shared.csproj` builds cleanly (0 errors). `dotnet test Tests/Shared.Tests/Shared.Tests.csproj` targets .NET 8 MSTest.
   - **Server Project**: `dotnet build Server/Server.csproj` builds cleanly (0 errors).
   - **Web Frontend**: `npm --prefix Zepwire.Web run build` builds Vite client in ~2s and emits to `Server/wwwroot/`. `npm --prefix Zepwire.Web test` runs Vitest and passes 7 tests.
   - **Server Tests**: `Tests/Server.Tests/` uses MSTest, Moq 4.18.4, and EF Core InMemory. `HubContextFixture.cs` is already available for mocking hubs. However, **zero unit tests currently exist for `ViewerHub`**. Additionally, `Server.Tests.csproj` has a configuration mismatch (`<Platforms>AnyCPU;x64;x86</Platforms>`) during project reference negotiation with `Server.csproj` that must be addressed for automated test execution.
   - **Environment Requirement**: All `dotnet` CLI commands in this macOS sandbox require `DOTNET_CLI_HOME=/tmp`.

---

## 1. Deep Dive: `Server/Hubs/ViewerHub.cs`

`ViewerHub` handles real-time remote control, screencast coordination, and interactive command execution between web technicians (`Viewer`) and desktop agent endpoints (`Caster`).

### 1.1 Class Attributes & Registration
- **Location**: `Server/Hubs/ViewerHub.cs:28-29`
```csharp
[ServiceFilter(typeof(ViewerAuthorizationFilter))]
public class ViewerHub : Hub
```
- **Vulnerability**: `ViewerAuthorizationFilter` is an MVC filter (`IAsyncAuthorizationFilter`). In ASP.NET Core SignalR, MVC filters are ignored.
- **Hub Endpoint**: In `Server/Program.cs:411`:
```csharp
app.MapHub<ViewerHub>("/hubs/viewer");
```
No endpoint-level authorization policy (such as `.RequireAuthorization()`) is attached to `/hubs/viewer`. Therefore, any anonymous client can connect to `/hubs/viewer`.

### 1.2 Comprehensive Inventory of All 21 Public Methods

| Line Range | Method Name | Return Type | Current Auth Checks | Authorization Flaw / Behavior |
|---|---|---|---|---|
| **68–117** | `SendIceCandidateToTarget` | `Task` | None | Relies solely on `Context.ConnectionId` matching an active session in `_sessionManager`. |
| **126–183** | `ExecuteCommandOnAgent` | `Task` | `IsAuthenticated`, user exists, L1 restriction, `DoesUserHaveAccessToDevice` | Well-guarded. Rejects via `TerminalOutput` message to caller. |
| **192–210** | `JoinTerminalSession` | `Task` | `IsAuthenticated`, `DoesUserHaveAccessToDevice` | Guards present, but **silently returns** without notifying caller when unauthorized. |
| **218–238** | `StartInteractiveTerminal` | `Task` | None explicit; checks if `userId != null` | **Silently returns** if unauthenticated or without device access. |
| **246–254** | `StopInteractiveTerminal` | `Task` | None explicit; checks if `userId != null` | **Silently returns** if unauthenticated or unauthorized. |
| **262–265** | `SendTerminalInput` | `Task` | None explicit; checks if `userId != null` | **Silently returns** if unauthenticated or unauthorized. |
| **273–276** | `ResizeTerminal` | `Task` | None explicit; checks if `userId != null` | **Silently returns** if unauthenticated or unauthorized. |
| **284–308** | `GetTerminalHistory` | `Task<string>` | `IsAuthenticated`, `DoesUserHaveAccessToDevice` | Returns `"Access denied"` string on failure. |
| **316–341** | `SendDiagnosticCommand` | `Task<Result>` | None | Returns `Result.Fail("Diagnostic command not permitted.")` on error, but does not verify caller access. |
| **349–406** | `LaunchDiagnosticTool` | `Task<Result>` | **None** | Checks only `SessionInfo.TargetConnectionId`. Unauthenticated caller can launch ProcMon/EventViewer/PowerShell diagnostics! |
| **414–441** | `RebootDevice` | `Task<Result>` | **None** | Checks only `SessionInfo.TargetConnectionId`. Unauthenticated caller can reboot target host! |
| **449–476** | `InvokeCtrlAltDel` | `Task<Result>` | **None** | Checks only `SessionInfo.TargetConnectionId`. Unauthenticated caller can trigger SAS / Ctrl+Alt+Del! |
| **484–512** | `ChangeWindowsSession` | `Task<Result>` | **None** | Checks only `SessionInfo.TargetConnectionId`. Unauthenticated caller can switch desktop session! |
| **524–641** | `SendScreenCastRequestToDevice` | `Task<Result>` | Flawed: checks `AccessKey` only; bypasses PIN if authenticated; **no device check** | **Critical flaw**. Unattended sessions require only `AccessKey` without user check; attended sessions skip PIN for any authenticated user without device check. |
| **649–653** | `SendRtcOfferToTarget` | `Task` | None | Relies on session context. |
| **661–688** | `SendRtcAnswerToTarget` | `Task` | None | Relies on session context. |
| **696–724** | `SendIceCandidateToAgent` | `Task` | None | Relies on session context. |
| **732–760** | `SendRtcOfferToAgent` | `Task` | None | Relies on session context. |
| **768–784** | `SendRtcAnswerToAgent` | `Task` | None | Relies on session context. |
| **792–820** | `UninstallAgents` | `Task<Result>` | `userId != null`, `DoesUserHaveAccessToDevice` | Checks `userId` and device permissions for all devices in target list. |
| **822–828** | `OnDisconnectedAsync` | `Task` | N/A | Cleans up session state. |

---

## 2. In-Depth Analysis of Vulnerable Methods

### 2.1 `SendScreenCastRequestToDevice` Vulnerability Analysis
- **Code Reference**: `Server/Hubs/ViewerHub.cs:524-641`
```csharp
public async Task<Result> SendScreenCastRequestToDevice(string sessionId, string accessKey, string requesterName)
{
    try
    {
        if (string.IsNullOrWhiteSpace(sessionId))
        {
            return Result.Fail("Session ID is required.");
        }

        if (!_sessionManager.TryGetSession(sessionId, out var session))
        {
            return Result.Fail("Session not found or has expired.");
        }

        // ...
        if (session.Mode == RemoteControlMode.Unattended)
        {
            if (string.IsNullOrWhiteSpace(accessKey) || 
                !AppUtils.FixedTimeEquals(session.AccessKey, accessKey))
            {
                return Result.Fail("Invalid access key for unattended session.");
            }
        }
        else
        {
            // For attended sessions, allow authenticated users or validate access key (support code)
            var isAuthenticated = Context.User?.Identity?.IsAuthenticated == true;
            if (!isAuthenticated)
            {
                if (string.IsNullOrWhiteSpace(accessKey) || 
                    !AppUtils.FixedTimeEquals(session.AccessKey, accessKey))
                {
                    return Result.Fail("Invalid access key for attended session.");
                }
            }
        }
        // ...
```

#### Why This Is Exploitable:
1. **Unattended Screencast Has No Caller Authentication or Authorization Check**:
   - An unattended session has an `AccessKey` generated when initiated by the server. If an attacker discovers or guesses `sessionId` and `accessKey`, `SendScreenCastRequestToDevice` proceeds immediately.
   - It **never checks** whether `Context.User?.Identity?.IsAuthenticated` is true.
   - It **never checks** `_dataService.DoesUserHaveAccessToDevice(session.DeviceId, user)`.
2. **Attended Screencast Bypasses Access Key for Cross-Tenant Technicians**:
   - For attended sessions, line 557 states: `var isAuthenticated = Context.User?.Identity?.IsAuthenticated == true; if (!isAuthenticated) { ... check accessKey ... }`.
   - If `isAuthenticated` is true, the `accessKey` (the customer's PIN) check is **skipped completely**.
   - And because there is no `_dataService.DoesUserHaveAccessToDevice(session.DeviceId, user)` call, an authenticated technician from Tenant A can provide a known/enumerated `sessionId` belonging to Tenant B, and will immediately be connected to the screen of Tenant B's machine!
3. **No Validation of One-Time Passwords (OTP)**:
   - When a user requests remote control via `RemoteControlController.cs` (`GetUnattendedSession`), an OTP is created via `_otpProvider.GetOtp(targetDevice.ID)`.
   - However, `ViewerHub.SendScreenCastRequestToDevice` does not inspect or validate OTPs via `_otpProvider.ValidateOtp(otp, deviceId)`.

### 2.2 Remote Diagnostics and Action Methods (`LaunchDiagnosticTool`, `RebootDevice`, `InvokeCtrlAltDel`, `ChangeWindowsSession`)
- **Code References**: `Server/Hubs/ViewerHub.cs:349-512`
All of these methods have the exact same signature and lack of authorization:
```csharp
public async Task<Result> RebootDevice()
{
    try
    {
        if (SessionInfo is null || string.IsNullOrWhiteSpace(SessionInfo.TargetConnectionId))
        {
            return Result.Fail("No active session found.");
        }

        await Clients.Client(SessionInfo.TargetConnectionId).SendAsync("RebootDevice");
        return Result.Ok();
    }
    catch (Exception ex)
    {
        _logger.LogError(ex, "Failed to reboot device");
        return Result.Fail("Failed to reboot device.");
    }
}
```
- **Vulnerability**: These methods assume that because `SessionInfo` is set on the hub connection, the caller must be authorized. If a caller established a session (or hijacked an unauthenticated/attended session), they can reboot the machine, invoke Ctrl+Alt+Del, or launch interactive diagnostic tools like PowerShell or Task Manager without ever being validated against device permissions.

### 2.3 Terminal Session Methods (`StartInteractiveTerminal`, etc.)
- **Code References**: `Server/Hubs/ViewerHub.cs:218-276`
```csharp
public async Task StartInteractiveTerminal(string deviceId, int cols, int rows)
{
    var userId = Context.UserIdentifier;
    if (string.IsNullOrEmpty(userId))
    {
        return; // Silent return! No error to client!
    }

    var user = await _dataService.GetUserById(userId);
    if (user is null || !await _dataService.DoesUserHaveAccessToDevice(deviceId, user))
    {
        return; // Silent return!
    }
    // ...
```
- **Vulnerability**: While they check `DoesUserHaveAccessToDevice`, failing authentication or authorization silently drops the request without notifying the caller (e.g. via `TerminalOutput` or `HubException`). The caller terminal hangs indefinitely with no feedback.

---

## 3. Caller Identity & Device Access Permissions Mechanism

### 3.1 Extracting Identity in SignalR
In ASP.NET Core SignalR:
1. **User ClaimsPrincipal**: Accessible via `Context.User`.
2. **Authentication Status**: `Context.User?.Identity?.IsAuthenticated == true`.
3. **User Identifier**: Configured via SignalR `IUserIdProvider` (by default extracts `ClaimTypes.NameIdentifier`).
   - In Zepwire, user ID can be obtained via:
     ```csharp
     var userId = Context.UserIdentifier ?? Context.User?.FindFirst(ClaimTypes.NameIdentifier)?.Value;
     ```
4. **Web Client Authentication**:
   - In `Zepwire.Web/src/lib/api.ts:832`, the SignalR connection is initialized with:
     ```typescript
     this.connection = new HubConnectionBuilder()
       .withUrl(hubUrl, {
         withCredentials: true,
         transport: HttpTransportType.WebSockets | HttpTransportType.ServerSentEvents
       })
       ...
     ```
   - Because `withCredentials: true` is set, the browser sends the `ZepwireAuthSession` authentication cookie during WebSocket upgrade or HTTP negotiation.
   - For unauthenticated attended guest callers (e.g. joining with a PIN), `Context.User?.Identity?.IsAuthenticated` is `false`.

### 3.2 Validating Device Access via `IDataService`
`Server/Services/DataService.cs:1044-1077` defines `DoesUserHaveAccessToDevice`:
```csharp
public async Task<bool> DoesUserHaveAccessToDevice(string deviceId, ZepwireUser user)
{
    var device = await _appDb.Devices.FirstOrDefaultAsync(x => x.ID == deviceId);
    if (device == null)
    {
        return false;
    }

    if (user.IsServerAdmin)
    {
        return true;
    }

    if (device.OrganizationID != user.OrganizationID)
    {
        // Support for MSP parent organizations
        var userOrg = await _appDb.Organizations.FirstOrDefaultAsync(x => x.ID == user.OrganizationID);
        if (userOrg == null || !userOrg.IsMsp)
        {
            return false;
        }

        var deviceOrg = await _appDb.Organizations.FirstOrDefaultAsync(x => x.ID == device.OrganizationID);
        if (deviceOrg == null || deviceOrg.ParentOrganizationID != user.OrganizationID)
        {
            return false;
        }
    }

    if (user.IsAdministrator || user.UserPermissions.Contains("inventory:view"))
    {
        return true;
    }

    var userGroups = await _appDb.DeviceGroupUsers
        .Where(x => x.UserID == user.Id)
        .Select(x => x.DeviceGroupID)
        .ToListAsync();

    return await _appDb.DeviceGroupDevices
        .AnyAsync(x => x.DeviceID == deviceId && userGroups.Contains(x.DeviceGroupID));
}
```

#### Rules Enforced by `DoesUserHaveAccessToDevice`:
1. Device must exist in DB.
2. Server Admins have global access.
3. User must be in the same organization as the device, OR the user belongs to an MSP organization whose child organization owns the device.
4. User must have administrative rights (`IsAdministrator`), the `inventory:view` permission, or belong to a `DeviceGroup` associated with the device.

---

## 4. Rejection Patterns for SignalR Methods

Depending on the method signature in `ViewerHub`, rejection must be tailored as follows:

| Method Type | Example Methods | Optimal Rejection Pattern |
|---|---|---|
| **Methods returning `Task<Result>`** | `SendScreenCastRequestToDevice`, `LaunchDiagnosticTool`, `RebootDevice`, `InvokeCtrlAltDel`, `ChangeWindowsSession` | Return `Result.Fail("Authentication required.")` or `Result.Fail("Access denied to device.")`. The SignalR client receives the failure result directly in the resolved Promise. |
| **Methods returning `Task` (Void / Fire-and-Forget)** | `ExecuteCommandOnAgent`, `JoinTerminalSession`, `StartInteractiveTerminal` | 1. Send feedback to caller: `await Clients.Caller.SendAsync("TerminalOutput", "\r\nAccess denied: unauthorized.\r\n");`<br>2. Alternatively or additionally, throw `HubException("Access denied.")` which rejects the client's `connection.invoke(...)` Promise. |
| **Severe / Rogue Violation** | Repeated spoofing or malicious probe | `Context.Abort()` to immediately tear down the underlying WebSocket/connection. |

---

## 5. Architectural Remediation Design

To comprehensively fix Finding 3 without breaking legitimate attended guest sessions:

### 5.1 Option A: SignalR `IHubFilter` (`ViewerHubFilter`)
As outlined in `REMEDIATION_IMPLEMENTATION_PLAN.md` §2.3:
Implement `IHubFilter`:
```csharp
public class ViewerHubFilter : IHubFilter
{
    // Inspects incoming hub invocations.
    // Enforces authentication or OTP/AccessKey validation before method execution.
}
```
And register in `Server/Program.cs`:
```csharp
builder.Services.AddSignalR(options => {
    options.AddFilter<ViewerHubFilter>();
});
```

### 5.2 Option B: Method-Level Guards in `ViewerHub`
In addition to or in combination with the filter:
1. **In `SendScreenCastRequestToDevice`**:
   - Extract caller: `var isAuthenticated = Context.User?.Identity?.IsAuthenticated == true;`
   - If unattended:
     - Require caller authentication (`isAuthenticated == true`) AND `DoesUserHaveAccessToDevice(session.DeviceId, user)`.
     - Validate `FixedTimeEquals(session.AccessKey, accessKey)`.
   - If attended:
     - If caller is authenticated: MUST check `DoesUserHaveAccessToDevice(session.DeviceId, user)` OR validate `accessKey` (the customer's support code).
     - If caller is unauthenticated (guest joining session): MUST validate `accessKey` (or verify OTP via `_otpProvider`).
2. **In Diagnostic / Control Methods (`LaunchDiagnosticTool`, `RebootDevice`, `InvokeCtrlAltDel`, etc.)**:
   - Verify caller authentication: `Context.User?.Identity?.IsAuthenticated == true`.
   - Retrieve target device from `SessionInfo.DeviceId`.
   - Verify `await _dataService.DoesUserHaveAccessToDevice(SessionInfo.DeviceId, user)`.
   - If unauthorized, return `Result.Fail("Access denied.")`.
3. **In Interactive Terminal Methods (`StartInteractiveTerminal`, `JoinTerminalSession`, etc.)**:
   - If unauthorized, call `await Clients.Caller.SendAsync("TerminalOutput", "Access denied.")` and/or throw `HubException`.

---

## 6. Build & Test Infrastructure Survey

### 6.1 Solution Layout
```
/Users/sam/Documents/zepwire/
├── Server/
│   ├── Server.csproj             (net8.0, ASP.NET Core Web API / SignalR)
│   ├── Hubs/ViewerHub.cs         (SignalR hub under investigation)
│   ├── Filters/ViewerAuthorizationFilter.cs (MVC filter)
│   └── Services/DataService.cs   (DoesUserHaveAccessToDevice)
├── Shared/
│   └── Shared.csproj             (net8.0 class library)
├── Zepwire.Web/
│   ├── package.json              (Vite, React 19, SignalR, Tailwind 4)
│   └── src/                      (React frontend, builds to Server/wwwroot)
└── Tests/
    ├── Server.Tests/
    │   ├── Server.Tests.csproj   (net8.0, MSTest, Moq 4.18.4, InMemory EF Core)
    │   ├── Mocks/HubContextFixture.cs
    │   └── ...
    └── Shared.Tests/
        ├── Shared.Tests.csproj   (net8.0, MSTest)
        └── ...
```

### 6.2 Build Commands & Status
1. **Environment Setup**:
   - macOS running Darwin.
   - `dotnet` CLI is version `10.0.403` targeting `net8.0`.
   - **Crucial**: Sandboxed user lacks default `$HOME` write access. All `dotnet` commands must be prefixed with `DOTNET_CLI_HOME=/tmp`.
2. **Shared Library**:
   ```bash
   DOTNET_CLI_HOME=/tmp dotnet build Shared/Shared.csproj
   ```
   **Status**: Succeeded (0 errors, 2 warnings regarding nuget index in sandbox).
3. **Server Application**:
   ```bash
   DOTNET_CLI_HOME=/tmp dotnet build Server/Server.csproj
   ```
   **Status**: Succeeded (0 errors, 4 warnings).
4. **Web Application**:
   ```bash
   npm --prefix Zepwire.Web run build
   ```
   **Status**: Succeeded in 2.07s. Compiles TypeScript and CSS into `Server/wwwroot`.
5. **Web Tests**:
   ```bash
   npm --prefix Zepwire.Web test
   ```
   **Status**: Succeeded in 1.45s. Vitest executed 2 test files and 7 tests, all passing.

### 6.3 Test Projects & Gaps
1. **Existing Test Frameworks**:
   - MSTest (`MSTest.TestFramework`, `MSTest.TestAdapter` v3.6.1).
   - Mocking: `Moq` v4.18.4.
   - Database: `Microsoft.EntityFrameworkCore.InMemory` v8.0.28.
   - `HubContextFixture<THub, THubClient>` exists in `Tests/Server.Tests/Mocks/HubContextFixture.cs`.
2. **Current Test Gaps for Finding 3**:
   - **Zero tests for `ViewerHub`**: There is currently no `ViewerHubTests.cs` in `Tests/Server.Tests/`.
   - **No SignalR Authorization Test**: There are no tests verifying that unauthorized callers are rejected from `SendScreenCastRequestToDevice`, `ExecuteCommandOnAgent`, or diagnostic methods.
3. **`Server.Tests.csproj` Build Issue Observed**:
   - Running `DOTNET_CLI_HOME=/tmp dotnet build Tests/Server.Tests/Server.Tests.csproj` fails on target `_GetProjectReferenceTargetFrameworkProperties`.
   - Cause: `Server.Tests.csproj` contains `<Platforms>AnyCPU;x64;x86</Platforms>` while `Server.csproj` has default platform configuration, causing MSBuild platform negotiation failure.
   - Fix for implementer: Align `Platforms` in `Server.Tests.csproj` or pass `-p:Platform=AnyCPU`.

---

## 7. Actionable Recommendations for Implementation

1. **Remove Inert MVC Filter Attribute**:
   Remove `[ServiceFilter(typeof(ViewerAuthorizationFilter))]` from `ViewerHub.cs` or replace with appropriate SignalR authorization.
2. **Enforce Authentication & Device Permissions in `SendScreenCastRequestToDevice`**:
   - Reject unauthenticated callers attempting unattended sessions.
   - For unattended sessions: validate `DoesUserHaveAccessToDevice(session.DeviceId, user)`.
   - For attended sessions: validate `DoesUserHaveAccessToDevice(session.DeviceId, user)` OR validate support PIN (`accessKey`). Never skip PIN without checking device access!
3. **Guard All Diagnostics and Management Invocations**:
   - In `LaunchDiagnosticTool`, `RebootDevice`, `InvokeCtrlAltDel`, `ChangeWindowsSession`: ensure caller is authenticated and has device access.
4. **Provide Explicit Rejection Feedback**:
   - Return `Result.Fail(...)` for result-returning methods.
   - Emit `TerminalOutput` error message and/or throw `HubException` for terminal and command methods.
5. **Add Comprehensive Unit Tests (`ViewerHubTests.cs`)**:
   - Test `SendScreenCastRequestToDevice`:
     - Unauthenticated caller -> returns `Result.Fail`.
     - Authenticated caller without device access -> returns `Result.Fail`.
     - Authenticated caller with device access and valid key -> succeeds.
     - Attended session with valid PIN -> succeeds.
   - Test `ExecuteCommandOnAgent`:
     - Caller without device access -> emits rejection output.
   - Test `RebootDevice` / `LaunchDiagnosticTool`:
     - Caller without device access -> returns `Result.Fail`.
