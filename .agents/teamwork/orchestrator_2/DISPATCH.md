## 2026-11-01T23:34:02Z
Implement Phase 1 Critical hotfixes from `REMEDIATION_IMPLEMENTATION_PLAN.md` (Finding 1: Admin setup token bypass in LoginController, Finding 2: SelfServiceApps/AgentHub RCE, Finding 3: ViewerHub command execution authorization) to secure the Zepwire platform against unauthenticated remote takeover and arbitrary execution.

Working directory: /Users/sam/Documents/zepwire
Integrity mode: development

Reference material:
- `REMEDIATION_IMPLEMENTATION_PLAN.md`
- `SECURITY_VERIFICATION_REPORT.md`

## Requirements

### R1. Admin Setup Token Bypass Remediation (Finding 1)
Remediate the administrative password setup vulnerability in `Server/API/LoginController.cs` by requiring a valid, non-empty setup token for all admin password setup requests. Eliminate automatic server-side generation of reset tokens when the token is missing or empty, validate provided tokens via Identity password reset, and require subsequent interactive login instead of automatically signing in the session.

### R2. Self-Service Application Execution Lockdown (Finding 2)
Remediate unauthenticated remote execution in `Server/API/SelfServiceAppsController.cs` and agent dispatch by enforcing authentication and authorization for both technician and workstation self-service contexts, validating device access permissions, and strictly resolving application download URLs and SHA256 hashes from the database catalog (`SelfServiceApps`) rather than accepting unverified client-supplied URLs.

### R3. SignalR ViewerHub Authorization Enforcement (Finding 3)
Remediate unauthenticated command execution and screencast authorization bypass in `Server/Hubs/ViewerHub.cs` by enforcing authentication and authorization on SignalR hub invocations, validating caller identity and tenant device access permissions before dispatching commands or screencast requests to agents, and rejecting unauthorized or unauthenticated invocations.

### R4. Verification and Regression Testing
Implement unit and integration tests covering the remediated endpoints and hub methods to verify that unauthorized requests are rejected and legitimate operations succeed. Verify that Server and Web Console projects build cleanly and existing automated tests pass without regression.

## Acceptance Criteria

### Finding 1: Admin Setup Security
- [ ] `CompleteAdminPasswordSetup` in `LoginController.cs` rejects requests with empty or missing `SetupToken` with HTTP 400 Bad Request.
- [ ] `CompleteAdminPasswordSetup` validates the provided token using Identity password reset verification and rejects invalid or expired tokens.
- [ ] Automatic fallback generation of password reset tokens when `SetupToken` is omitted is eliminated.
- [ ] Successful password setup requires interactive sign-in rather than automatically establishing an authenticated session.

### Finding 2: Self-Service Apps Security
- [ ] `InstallApp` and `UninstallApp` endpoints enforce authorization checks for authenticated technicians and workstation self-service callers.
- [ ] Cross-tenant requests targeting devices belonging to a different organization are rejected with HTTP 403 Forbidden.
- [ ] Application deployment resolves `DownloadUrl` and `SHA256Hash` strictly from the database catalog record, discarding client-supplied URLs.
- [ ] Requests for non-existent devices or applications return HTTP 404 Not Found.

### Finding 3: SignalR ViewerHub Authorization
- [ ] Invocations of sensitive methods on `ViewerHub` (including `SendScreenCastRequestToDevice` and command execution) enforce caller authentication and device access authorization.
- [ ] Invocations from unauthenticated or unauthorized callers are rejected.
- [ ] Authorized technicians with proper device permissions can successfully initiate sessions.

### Build & Verification
- [ ] `dotnet build` succeeds for `Server` and `Shared` projects with 0 compilation errors.
- [ ] `Zepwire.Web` builds cleanly with 0 TypeScript and compilation errors.
- [ ] Automated tests covering Findings 1, 2, and 3 pass.
- [ ] All pre-existing unit and integration tests continue to pass without regression.
