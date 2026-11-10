# Project: Phase 1 Critical Hotfixes Remediation

## Architecture
- **Web API Security**:
  - `Server/API/LoginController.cs`: Administrative setup token validation via Identity `ResetPasswordAsync`, rejection of missing/empty tokens, removal of automatic token generation and automatic session sign-in (`requiresSignIn: true`), uniform error message to prevent oracle leaks.
  - `Server/API/SelfServiceAppsController.cs`: Dual-identity access control (Technician RBAC via `DoesUserHaveAccessToDevice` vs Workstation token validation via `ServerVerificationToken`), strict catalog resolution of `DownloadUrl` and `SHA256Hash` from `AppDb.SelfServiceApps` (discarding client input to eliminate RCE), cross-tenant 403 rejection, and 404 for missing entities.
- **SignalR Hub Security**:
  - `Server/Hubs/ViewerHub.cs`: Authorization enforcement on sensitive hub invocations (`SendScreenCastRequestToDevice`, `LaunchDiagnosticTool`, `RebootDevice`, `InvokeCtrlAltDel`, `ChangeWindowsSession`, and terminal commands), checking caller identity and device access permissions via `DoesUserHaveAccessToDevice`, rejecting unauthorized callers with `Result.Fail` / error output / `HubException`.
- **Test Infrastructure**:
  - `Tests/Server.Tests/`: MSTest, Moq, `HubContextFixture`, tests for `LoginController`, `SelfServiceAppsController`, and `ViewerHub`. Platform configuration alignment if needed.
  - `Zepwire.Web`: Vite + TypeScript + Vitest.

## Feature Inventory
| # | Feature | Description | Milestone | Source |
|---|---------|-------------|-----------|--------|
| 1 | Admin Setup Token Enforcement | Reject empty/missing SetupToken with 400 Bad Request | M1 | R1, Finding 1 |
| 2 | Identity Password Reset Validation | Validate token via ResetPasswordAsync, return uniform error | M1 | R1, Finding 1 |
| 3 | Auto-Generation Fallback Removal | Eliminate server-side password reset token generation fallback | M1 | R1, Finding 1 |
| 4 | Interactive Login Requirement | Require interactive sign-in; do not call SignInAsync | M1 | R1, Finding 1 |
| 5 | LoginController Unit Tests | Cover missing, invalid, and valid setup token flows | M1 | R4, Finding 1 |
| 6 | SelfService Dual Identity Auth | Enforce RBAC for technicians and token validation for workstations | M1 | R2, Finding 2 |
| 7 | SelfService Cross-Tenant 403 | Reject cross-tenant device access with HTTP 403 Forbidden | M1 | R2, Finding 2 |
| 8 | SelfService Catalog Lockdown | Resolve DownloadUrl & SHA256Hash strictly from DB, discard client input | M1 | R2, Finding 2 |
| 9 | SelfService 404 Handling | Return HTTP 404 for missing device, missing app, or offline agent | M1 | R2, Finding 2 |
| 10 | SelfServiceApps Unit Tests | Author comprehensive test suite in SelfServiceAppsControllerTests.cs | M1 | R4, Finding 2 |
| 11 | ViewerHub Screencast Authorization | Enforce authentication & DoesUserHaveAccessToDevice on SendScreenCastRequestToDevice | M1 | R3, Finding 3 |
| 12 | ViewerHub Device Control Authorization | Enforce auth & access check on LaunchDiagnosticTool, RebootDevice, CAD, SessionChange | M1 | R3, Finding 3 |
| 13 | ViewerHub Terminal Auth & Error Feedback | Enforce auth on interactive terminal methods with explicit feedback | M1 | R3, Finding 3 |
| 14 | ViewerHub Rejection Semantics | Return Result.Fail / TerminalOutput / HubException for unauthorized calls | M1 | R3, Finding 3 |
| 15 | ViewerHub Unit Tests | Author comprehensive test suite in ViewerHubTests.cs | M1 | R4, Finding 3 |
| 16 | Server and Shared Clean Build | Verify dotnet build with 0 errors | M2 | R4, Build |
| 17 | Zepwire.Web Clean Build & Tests | Verify npm run build & vitest with 0 errors | M2 | R4, Build |
| 18 | Full Test Suite Execution | Verify all unit & integration tests pass with 0 regressions | M2 | R4, Verification |

## Milestones
| # | Name | Scope | Dependencies | Status |
|---|------|-------|-------------|--------|
| M1 | Phase 1 Hotfixes Implementation & Unit Tests | LoginController hardening, SelfServiceApps verification & tests, ViewerHub authorization & tests, Server.Tests platform alignment | none | DONE |
| M2 | Full Verification, Build & Regression Guard | Clean builds (Server, Shared, Web), full automated test suite run, adversarial audit | M1 | DONE |

## Interface Contracts
### Finding 1: CompleteAdminPasswordSetup
- `POST /api/Login/complete-admin-password-setup`
- Body: `{ email: string, setupToken: string, newPassword: string }`
- Missing/empty fields: HTTP 400 Bad Request (`"Email, setup token, and new password are required."`)
- Unknown user or invalid/expired token: HTTP 400 Bad Request (`"Invalid or expired setup token."`)
- Success: HTTP 200 OK (`{ success: true, message: "Password setup successful. Please sign in with your new credentials.", requiresSignIn: true }`)

### Finding 2: SelfServiceApps
- `POST /api/SelfServiceApps/install`
- Body: `{ deviceId: string, appId?: string, name?: string, downloadUrl?: string, sha256Hash?: string }`
- Missing device: HTTP 404 Not Found
- Technician without device access: HTTP 403 Forbidden
- Workstation with invalid X-Device-Verification-Token: HTTP 403 Forbidden
- Missing app catalog entry: HTTP 404 Not Found
- App belonging to different organization than device: HTTP 403 Forbidden
- Offline agent: HTTP 404 Not Found
- Success: HTTP 200 OK (dispatches DB catalog's DownloadUrl and SHA256Hash to agent)

### Finding 3: ViewerHub
- Hub endpoint: `/hubs/viewer`
- `SendScreenCastRequestToDevice(sessionId, accessKey, ...)`:
  - Caller must have device access via `DoesUserHaveAccessToDevice` for target device
  - Returns `Result.Fail("Access denied to target device.")` if unauthorized
- `LaunchDiagnosticTool(toolType)` / `RebootDevice()` / `InvokeCtrlAltDel()` / `ChangeWindowsSession(sessionId)`:
  - Must verify caller identity and `DoesUserHaveAccessToDevice`
  - Rejects unauthorized invocations via `Result.Fail` or `HubException`

## Code Layout & Write Boundaries
- **Milestone 1 Exclusive Files**:
  - `Server/API/LoginController.cs`
  - `Server/API/SelfServiceAppsController.cs`
  - `Server/Hubs/ViewerHub.cs`
  - `Tests/Server.Tests/LoginControllerTests.cs`
  - `Tests/Server.Tests/SelfServiceAppsControllerTests.cs`
  - `Tests/Server.Tests/ViewerHubTests.cs`
  - `Tests/Server.Tests/Server.Tests.csproj`
- **Milestone 2 (Verification & Regression Guard)**:
  - Full test execution across all projects
  - No source code edits unless fixing discovered regressions
