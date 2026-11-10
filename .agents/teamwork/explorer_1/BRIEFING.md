# BRIEFING — 2026-11-01T20:07:30Z

## Mission
Independent empirical verification of Findings 1, 2, 3, and 4 from the Security Audit Report against the Zepwire codebase.

## 🔒 My Identity
- Archetype: explorer
- Roles: investigator, synthesizer
- Working directory: /Users/sam/Documents/zepwire/.agents/teamwork/explorer_1
- Original parent: badde952-44f9-4b03-b5b0-09b12fa9dd19
- Milestone: Independent Verification of Findings 1-4

## 🔒 Key Constraints
- Read-only investigation — do NOT implement or modify source code
- Files for content delivery, Messages for coordination
- Strict 5-component handoff report

## Current Parent
- Conversation ID: badde952-44f9-4b03-b5b0-09b12fa9dd19
- Updated: 2026-11-01T20:04:00Z

## Investigation State
- **Explored paths**:
  - `Server/API/LoginController.cs` (lines 145-175, 302-425, 426-520)
  - `Shared/Entities/ZepwireUser.cs` (line 27)
  - `Server/Program.cs` (lines 188-202, 609)
  - `Server/API/ServerConfigController.cs` (lines 170-280)
  - `Server/API/SelfServiceAppsController.cs` (lines 1-60, 260-340)
  - `Agent/Services/AgentHubConnection.cs` (lines 990-1200)
  - `Server/Hubs/ViewerHub.cs` (lines 1-75, 120-180)
  - `Server/Filters/ViewerAuthorizationFilter.cs` (lines 1-62)
  - `Server/Hubs/AgentHub.cs` (lines 1-60, 135-185, 320-390, 1030-1060)
- **Key findings**:
  - Finding 1 CONFIRMED: `CompleteAdminPasswordSetup` in `LoginController.cs:433-490` allows unauthenticated callers to supply an empty `SetupToken` for any approved admin (where `IsServerAdminApproved == true`, which is the default for Root Admin and all users in `ZepwireUser.cs:27`), prompting the server to generate a reset token and reset password to caller's choice, logging them in via `SignInAsync`.
  - Finding 2 CONFIRMED: `InstallApp` (`SelfServiceAppsController.cs:263-299`) and `UninstallApp` (`lines 301-332`) lack authorization attributes. The `userRes.IsSuccess` condition causes unauthenticated requests to bypass organization checks. Caller controls `DownloadUrl` and `SHA256Hash`. Agent (`AgentHubConnection.cs:992-1200`) runs as `SYSTEM`/`root`, verifies the caller-provided hash against the downloaded file, and executes it directly (`powershell.exe Bypass`, `sudo dpkg -i`, `sudo installer`, etc.).
  - Finding 3 CONFIRMED: `ViewerHub.cs:17` uses `[ServiceFilter(typeof(ViewerAuthorizationFilter))]`, but `ViewerAuthorizationFilter` implements `IAsyncAuthorizationFilter` (MVC filter), which is ignored by SignalR. `ExecuteCommandOnAgent` (`ViewerHub.cs:126-177`) has no `[Authorize]`. If `userId` is null (unauthenticated caller), the permission checks `if (!string.IsNullOrWhiteSpace(userId))` are skipped entirely, and the command is dispatched to run as `SYSTEM`/`root` (`runAsSystem = true`).
  - Finding 4 CONFIRMED: In `AgentHub.cs:345-351`, `DeviceCameOnline` contains inverted token check `existingDevice.ServerVerificationToken != verificationToken`. Instead of rejecting an unmatched token, it updates and overwrites the legitimate token with the attacker's rogue token and registers the connection.
- **Unexplored areas**: None for target findings 1-4. All 4 findings verified empirically with exact code lines and call chains.

## Key Decisions Made
- All 4 findings are confirmed as severe vulnerabilities.
- Writing complete detailed empirical analysis to `analysis.md`.
- Writing 5-component handoff report to `handoff.md`.

## Artifact Index
- DISPATCH.md — Recorded instructions from parent
- BRIEFING.md — Working memory and context
- progress.md — Liveness heartbeat
- analysis.md — Full detailed verification report (generating)
- handoff.md — 5-component handoff report (generating)
