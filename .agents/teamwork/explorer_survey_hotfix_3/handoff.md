# Handoff Report — Finding 3 & Verification Survey

**Agent**: explorer_survey_hotfix_3  
**Date**: 2026-11-02  
**Mission**: Investigation of Finding 3 (ViewerHub command execution and screencast authorization) and verification/build infrastructure.  
**Survey Document**: `/Users/sam/Documents/zepwire/.agents/teamwork/explorer_survey_hotfix_3/survey_finding3.md`

---

## 1. Observation

1. **ViewerHub Hub Decoration**:
   - `Server/Hubs/ViewerHub.cs:28`: Decorator is `[ServiceFilter(typeof(ViewerAuthorizationFilter))]`.
   - `Server/Filters/ViewerAuthorizationFilter.cs:17`: Implements `IAsyncAuthorizationFilter`.
   - ASP.NET Core SignalR does not invoke MVC action/authorization filters. No `[Authorize]` attribute or SignalR `IHubFilter` is configured on `ViewerHub` or in `Server/Program.cs:411` (`app.MapHub<ViewerHub>("/hubs/viewer")`).

2. **SendScreenCastRequestToDevice Flaws**:
   - `Server/Hubs/ViewerHub.cs:524-641`:
     - Unattended mode (`lines 547-554`): Only validates `FixedTimeEquals(session.AccessKey, accessKey)`. It does **not** check `Context.User?.Identity?.IsAuthenticated` or `_dataService.DoesUserHaveAccessToDevice(session.DeviceId, user)`.
     - Attended mode (`lines 557-568`): If `Context.User?.Identity?.IsAuthenticated == true`, access key validation is bypassed entirely, and no device access check is performed. An authenticated technician in Tenant A can join an attended session in Tenant B with just `sessionId`.
     - Disconnect from OTP: `RemoteControlController.cs:64` generates OTPs via `_otpProvider.GetOtp(targetDevice.ID)`, but `ViewerHub` does not validate them against `_otpProvider`.

3. **Remote Diagnostics & Management Invocations**:
   - `LaunchDiagnosticTool` (`lines 349-406`), `RebootDevice` (`lines 414-441`), `InvokeCtrlAltDel` (`lines 449-476`), `ChangeWindowsSession` (`lines 484-512`): Rely solely on `SessionInfo` cached on connection. None check authentication or call `DoesUserHaveAccessToDevice`.
   - `StartInteractiveTerminal` (`lines 218-238`), `StopInteractiveTerminal` (`lines 246-254`), `SendTerminalInput` (`lines 262-265`), `ResizeTerminal` (`lines 273-276`): Silently return if unauthenticated or without device access, without notifying the caller.
   - `ExecuteCommandOnAgent` (`lines 126-183`): Enforces `IsAuthenticated` and `DoesUserHaveAccessToDevice`, rejecting unauthorized callers via `Clients.Client(Context.ConnectionId).TerminalOutput`.

4. **Caller Identity & Device Access Verification Mechanism**:
   - Caller identity is extracted via `Context.UserIdentifier ?? Context.User?.FindFirst(ClaimTypes.NameIdentifier)?.Value`.
   - Access verification uses `_dataService.DoesUserHaveAccessToDevice(deviceId, user)` (`Server/Services/DataService.cs:1044-1077`), enforcing server admin, tenant/MSP organization boundaries, and administrator/inventory/device group permissions.

5. **Build and Test Environment**:
   - Environment requires `DOTNET_CLI_HOME=/tmp` to execute .NET commands in the macOS sandbox.
   - `DOTNET_CLI_HOME=/tmp dotnet build Shared/Shared.csproj`: Succeeded (0 errors).
   - `DOTNET_CLI_HOME=/tmp dotnet build Server/Server.csproj`: Succeeded (0 errors).
   - `npm --prefix Zepwire.Web run build`: Succeeded (Vite build into `Server/wwwroot`, 2.07s).
   - `npm --prefix Zepwire.Web test`: Succeeded (Vitest, 2 test files, 7 tests passed).
   - `Tests/Server.Tests/`: Contains MSTest, Moq 4.18.4, and `HubContextFixture.cs`. Currently has zero tests for `ViewerHub`. Building `Server.Tests.csproj` encounters a platform configuration negotiation error with `Server.csproj` (`<Platforms>AnyCPU;x64;x86</Platforms>`).

---

## 2. Logic Chain

1. **From Observation 1**: Because `ViewerAuthorizationFilter` is an MVC filter and SignalR hub endpoints bypass MVC filters, `ViewerHub` is open to unauthenticated connections by default.
2. **From Observation 2**: Because `SendScreenCastRequestToDevice` omits `DoesUserHaveAccessToDevice` checks for unattended sessions and bypasses PIN validation for any authenticated user in attended sessions, any user who obtains a session ID can view and control target screens across tenant boundaries.
3. **From Observation 3**: Because diagnostic/reboot hub methods assume connection presence equates to authorization, unauthorized callers in active sessions can issue destructive host commands (reboot, CAD, diagnostic tools).
4. **From Observation 4**: Rejection must use `Result.Fail(...)` for `Task<Result>` methods, error callbacks (`TerminalOutput`) and/or `HubException` for `Task` methods, and `Context.Abort()` for malicious unauthenticated connections.
5. **From Observation 5**: Verification of the fix requires unit testing `ViewerHub` using Moq and MSTest in `Tests/Server.Tests/`, which requires aligning project platform settings.

---

## 3. Caveats

1. **Guest Attended Support Scenarios**: Attended sessions allow external end-users or guest callers to enter a PIN/access code without an active tenant account. Any fix must not block unauthenticated users who possess a valid attended session PIN or OTP.
2. **Client-Side Web Verification**: `Zepwire.Web/src/lib/ViewerHubConnection.ts` and `api.ts` expect `Result` payloads from `SendScreenCastRequestToDevice`. Returning `Result.Fail` preserves client contract compatibility.
3. **Read-Only Scope**: This report conducted read-only exploration without modifying any code or project files.

---

## 4. Conclusion

Finding 3 is completely mapped. To remediate:
1. Update `SendScreenCastRequestToDevice` in `Server/Hubs/ViewerHub.cs` to verify `_dataService.DoesUserHaveAccessToDevice(session.DeviceId, user)` for authenticated callers (unattended and attended), and enforce access key validation.
2. Add caller authentication and `DoesUserHaveAccessToDevice` validation to `LaunchDiagnosticTool`, `RebootDevice`, `InvokeCtrlAltDel`, and `ChangeWindowsSession`.
3. Provide explicit error feedback (via `TerminalOutput` / `HubException`) instead of silent returns for interactive terminal methods.
4. Implement `ViewerHubTests.cs` in `Tests/Server.Tests/` covering authorized and unauthorized flows across screencast, command execution, and device control.

---

## 5. Verification Method

To independently verify the survey observations:
1. **Inspect ViewerHub and Filters**:
   ```bash
   grep -n "ViewerAuthorizationFilter" Server/Hubs/ViewerHub.cs Server/Filters/ViewerAuthorizationFilter.cs
   ```
2. **Inspect SendScreenCastRequestToDevice Logic**:
   ```bash
   sed -n '524,641p' Server/Hubs/ViewerHub.cs
   ```
3. **Verify Build of Shared, Server, and Web**:
   ```bash
   DOTNET_CLI_HOME=/tmp dotnet build Shared/Shared.csproj
   DOTNET_CLI_HOME=/tmp dotnet build Server/Server.csproj
   npm --prefix Zepwire.Web run build
   npm --prefix Zepwire.Web test
   ```
4. **Inspect Test Fixture**:
   ```bash
   cat Tests/Server.Tests/Mocks/HubContextFixture.cs
   ```
