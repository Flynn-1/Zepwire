## 2026-11-01T20:36:28Z
You are Worker 3 (teamwork_worker) in .agents/teamwork/worker_3.
Your task is to revise and polish /Users/sam/Documents/zepwire/REMEDIATION_IMPLEMENTATION_PLAN.md to address all findings and feedback from Reviewer 2, Challenger 1, and Challenger 2.

MANDATORY INTEGRITY WARNING:
DO NOT CHEAT. All implementations must be genuine. DO NOT hardcode test results, create dummy/facade implementations, or circumvent the intended task. A teamwork_auditor will independently verify your work. Integrity violations WILL be detected and your work WILL be rejected.

CRITICAL INSTRUCTIONS:
- You MUST read /Users/sam/Documents/zepwire/.agents/teamwork/ORIGINAL_REQUEST.md before starting work.
- Read the existing deliverable /Users/sam/Documents/zepwire/REMEDIATION_IMPLEMENTATION_PLAN.md.
- Read the detailed challenge reports:
  * /Users/sam/Documents/zepwire/.agents/teamwork/reviewer_2/analysis.md & handoff.md
  * /Users/sam/Documents/zepwire/.agents/teamwork/challenger_1/analysis.md & handoff.md
  * /Users/sam/Documents/zepwire/.agents/teamwork/challenger_2/analysis.md & handoff.md
- EXCLUSIVE WRITE BOUNDARY: You have exclusive ownership of /Users/sam/Documents/zepwire/REMEDIATION_IMPLEMENTATION_PLAN.md.
  DO NOT edit or modify any other files in the repository (especially no source code or test files!).
- You must update your progress.md periodically as your liveness heartbeat.

SPECIFIC REQUIRED REVISIONS TO REMEDIATION_IMPLEMENTATION_PLAN.md:
1. Finding 2 (SelfServiceAppsController.cs):
   - In Shared/Entities/SelfServiceApp.cs, verify that SelfServiceApp does NOT have an IsActive property. Remove !app.IsActive.
   - SelfServiceApp.ID is a string, so look up using request.AppId.ToString() (or string AppId).
   - In InstallApp & UninstallApp, replace return Forbid("message") with return StatusCode(StatusCodes.Status403Forbidden, "message") or return Forbid(); (in ASP.NET Core ControllerBase.Forbid(string) treats the argument as an authenticationScheme, throwing an InvalidOperationException at runtime).
   - Ensure the user model accommodates both internal technician users and workstation self-service portal users.

2. Finding 4 & Section 7.2 (AgentHub.cs & Database Migration):
   - In Section 7.2, DELETE the destructive SQL migration UPDATE Devices SET ServerVerificationToken = LOWER(HEX(RANDOMBLOB(16))) which would brick/lock out the enrolled fleet on reconnect!
   - Document the safe first-reconnect enrollment branch in DeviceCameOnline (else if (!string.IsNullOrEmpty(verificationToken)) existingDevice.ServerVerificationToken = verificationToken; await db.SaveChangesAsync();) for zero-downtime, non-bricking token establishment.

3. Finding 5 (ValidateDeviceAccessAttribute.cs & ValidateDeviceAccessFilter):
   - Eliminate ambient header injection: Do NOT trust raw incoming Request.Headers["OrganizationID"]. Require authenticated identity first: check http.Items["ValidatedApiToken"] (populated by ApiAuthorizationFilter) or http.User.Identity.IsAuthenticated.
   - Add MSP Parent-Child hierarchy check: when validating an API token, verify either d.OrganizationID == token.OrganizationID OR db.Organizations.Any(o => o.ID == d.OrganizationID && o.ParentOrganizationId == token.OrganizationID).
   - Support Server Admin API keys with FullAccess.
   - In DevicesController.cs:265 TriggerScan, ensure both session users and API token callers are accommodated.

4. Finding 6 (TLS Validation & Enterprise Fleets):
   - In addition to eliminating unconditional bypasses in release builds, provide explicit configuration and code blueprints for enterprise on-premises fleets using internal enterprise CAs or self-signed certs (e.g. OS root store CA integration and pinning server certificate SHA-256 thumbprint in appsettings.json via CustomServerCertificateThumbprint).

5. Finding 7 (ClientDownloadsController.cs):
   - Fix compiler error: replace _dataService.GetOrganization(...) with await _dataService.GetOrganizationById(...) (which returns Task<Result<Organization>>).

6. Finding 8 (DesktopHub.cs, ViewerHub.cs, and Desktop.UI):
   - Handshake DTO: Update DesktopHub.GetSessionID to return an AttendedSessionCredentialsDto { SessionId, AccessPin } (or tuple), rather than Task<string>, and document that DesktopHubConnection and Desktop.UI display both the 9-digit Session ID and 6-digit Access PIN to the end user.
   - Attended PIN Hardening:
     * Enforce maximum 5 failed PIN attempts per session before evicting from _sessionCache.
     * Add 15-minute inactivity TTL for attended sessions in RemoteControlSessionCache.RemoveExpiredSessions.
     * Add null-guard before Encoding.UTF8.GetBytes(session.AccessKey).
     * Set SessionInfo.OrganizationId for attended sessions from enrolled devices.

7. Finding 10 (Zepwire.Web DOM XSS):
   - In addition to fixing innerHTML = ... in the error catch block, include the Before/After remediation snippet for the initial tab loading screen newTab.document.write(...) which interpolates asset.brandModel || asset.hostname || asset.id unescaped.

8. Test Scaffolding & Assertions:
   - Fix test assertions: use as UnauthorizedObjectResult (not UnauthorizedResult).
   - Fix LoginController.CompleteAdminPasswordSetupRequest qualification and test data references (Org1Admin1).

DELIVERABLE:
Write the complete revised REMEDIATION_IMPLEMENTATION_PLAN.md to /Users/sam/Documents/zepwire/REMEDIATION_IMPLEMENTATION_PLAN.md.
Write your handoff report to /Users/sam/Documents/zepwire/.agents/teamwork/worker_3/handoff.md.
Then send a completion message back to me (conversation ID badde952-44f9-4b03-b5b0-09b12fa9dd19).
