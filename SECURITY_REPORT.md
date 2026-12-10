# Zepwire Security Analysis Report

**Generated:** December 8, 2026  
**Project:** Zepwire (Remote Monitoring & Management platform)  
**Repository:** Flynn-1/Zepwire  
**Analysis Scope:** Server, Agent, Desktop UI, Shared components, Docker configuration

---

## Executive Summary

Zepwire is an RMM (Remote Monitoring & Management) platform with server, agent, and desktop client components. The platform provides device management, remote control, scripting, MDM (Mobile Device Management), and patching capabilities. This security analysis identified multiple **medium to high severity findings**, primarily related to:

1. **Sensitive data exposure in configuration files**
2. **Database design storing encryption keys in plaintext**
3. **Potential command injection vectors in script execution**
4. **Debug/Development artifacts in production code**

The overall security posture is **acceptable for internal/enterprise use** but requires attention to the identified issues before public cloud deployment.

---

## Security Findings by Severity

### ⚠️ HIGH SEVERITY

#### 1. Plaintext Storage of MDM Certificates, Passwords, and Device Secrets

**Location:** `Shared/Entities/MdmEntities.cs` (lines 15-31, 71, 76, 101)
**Database Migrations:** `Server/Migrations/*/20261206010000_AddMdmPhase1.cs`, `20261206050000_AddMdmPhase4.cs` (all 3 providers)
**Usage:** `Server/API/MdmController.cs` (lines 331-332, 1189, 1569, 1697, 1805-1810); `Server/Services/MdmService.cs` (lines 87-114, 1068)

**Finding:** The `MdmConfig` and `MdmDevice` entities store sensitive secrets in plaintext:
- `PushCertP12Base64` & `PushCertPassword` (500 chars, no encryption)
- `IdentityCaP12Base64` & `IdentityCaPassword` (200 chars, no encryption)
- `UnlockTokenBase64` - MDM device unlock token (`MdmDevice`, line 71)
- `ActivationLockBypassCode` - Activation Lock bypass code (`MdmDevice`, line 101)

```csharp
public string? PushCertP12Base64 { get; set; }
[StringLength(500)]
public string? PushCertPassword { get; set; }
public string? IdentityCaP12Base64 { get; set; }
[StringLength(200)]
public string? IdentityCaPassword { get; set; }
```

**Impact:** If the database is compromised, attackers gain access to Apple MDM certificates and passwords, enabling:
- Device enrollment manipulation
- Push notification interception
- MDM command injection to managed devices

**Recommendation:** Encrypt sensitive fields at rest using ASP.NET Core Data Protection or a dedicated secrets management solution (Azure Key Vault, HashiCorp Vault).

---

#### 2. FileVault Recovery Key Stored in Plaintext in Database

**Location:** `Shared/Entities/MdmEntities.cs` (line 76, on `MdmDevice`); `Server/API/MdmController.cs` (line 1697)
**Database Migrations:** `Server/Migrations/*/20261206010000_AddMdmPhase1.cs` (all 3 providers)

**Finding:** FileVault recovery keys are stored in plaintext in the `MdmDevice` entity:

```csharp
[StringLength(200)]
public string? FileVaultRecoveryKey { get; set; }
```

The key is populated via MDM commands and stored at line 1697 of `MdmController.cs`:
```csharp
device.FileVaultRecoveryKey = prk.ToString();
```

**Impact:** Database breach exposes all FileVault recovery keys for enrolled Mac devices, allowing decryption of sensitive user data.

**Recommendation:** Hash or encrypt FileVault recovery keys. Consider using a hardware security module (HSM) for key storage.

---

#### 3. Cross-Tenant IDOR in MDM Device Endpoints (CRITICAL/HIGH)

**Location:** `Server/API/MdmController.cs` (lines 893, 1179, 1426, 1439, 1461)

**Finding:** Device-targeted MDM endpoints (`DeleteDevice`, `DisenrollDevice`, `QueueAndWake`, `RequestActivationLockBypass`, `Lock`, `Erase`, `PushFileVault`, `PushCustomProfile`, `SyncDevice`, `RefreshUsers`, etc.) look up devices via `db.MdmDevices.FindAsync(udid)` **without verifying `device.OrganizationID`** against the caller's organization, and `MdmController` does not apply `[ValidateDeviceAccess]`.

**Impact:** Any authenticated user with `inventory:edit` (or `inventory:view` for sync/refresh) in Organization A can lock, wipe (`Erase`), delete, disenroll, push profiles to, or retrieve Activation Lock bypass codes for Organization B's MDM devices if they know or guess the `udid`.

**Recommendation:** Enforce organization/tenant ownership checks on `device.OrganizationID` (or apply `[ValidateDeviceAccess]`) on all `udid`-scoped endpoints in `MdmController`.

---

#### 4. Unauthenticated Apple MDM Protocol Endpoints (`[AllowAnonymous]`)

**Location:** `Server/API/MdmController.cs` (`CheckIn` lines 1501-1540; `ServerCheck` lines 1634-1670)

**Finding:** `CheckIn` (`/api/Mdm/checkin`) and `ServerCheck` (`/api/Mdm/server`) are marked `[AllowAnonymous]` and do not validate Apple MDM client certificates (mTLS) or `Mdm-Signature` headers. Furthermore, `CheckIn` accepts `orgId` directly from the query string.

**Impact:** Anyone on the network can enroll or overwrite `MdmDevice` records in any organization (`orgId`), or spoof command acknowledgments, `PushMagic`, `DeviceTokenBase64`, `UnlockTokenBase64`, and `FileVaultRecoveryKey` for any known `UDID`.

**Recommendation:** Enforce mTLS client certificate validation or `Mdm-Signature` cryptographic verification on `/api/Mdm/checkin` and `/api/Mdm/server`, and validate enrollment tokens instead of trusting a raw `orgId` query parameter.

---

### ⚠️ MEDIUM SEVERITY

#### 5. ConnectionInfo.json Tracked in Git with Live Credentials and Tokens

**Location:** `Agent/ConnectionInfo.json`
**Referenced by:** `Agent/Services/AgentHubConnection.cs` (line 178, 214, 234, 1770-1771, 1843, 1860, 1995-2006); `Desktop.Win/Program.cs`; `Desktop.Shared/Services/BrandingProvider.cs`; `Setup/Program.cs`

**Finding:** Sample configuration file contains:
```json
{
  "DeviceID": "4b4a8c1f-cb79-474f-95c3-73b5c8bf57d7",
  "Host": "http://localhost:5000",
  "OrganizationID": "e8f4ad87-4a4b-4da1-bcb2-1788eaeb80e8",
  "ServerVerificationToken": "ad332fbb-2251-450e-be5f-45c89612cc4e"
}
```

**Impact:** This file should never be committed to version control. It reveals:
- Organization identifiers (tenant information disclosure)
- Server verification tokens that could be used for device impersonation

**Recommendation:** `Agent/ConnectionInfo.json` is **currently tracked in git** (`git ls-files Agent/ConnectionInfo.json` returns it) despite `.gitignore` rules. Immediately untrack it (`git rm --cached Agent/ConnectionInfo.json`), rotate the exposed `ServerVerificationToken`, and regenerate on first run with a unique token.

---

#### 6. Debug/Dev Ports Whitelisted in CORS Policy

**Location:** `Server/Program.cs` (lines 380-398)

**Finding:** The CORS policy unconditionally allows development ports:
```csharp
foreach (var devOrigin in new[] { "http://localhost:3000", "http://localhost:5173", "http://localhost:5174" })
{
    if (!origins.Contains(devOrigin))
        origins.Add(devOrigin);
}
```

**Impact:** Development server origins are always allowed, potentially exposing the API to development environments in production.

**Recommendation:** Remove hardcoded development origins from production builds. Use compile-time conditionals or environment-specific configuration.

---

#### 7. Weak CSRF Middleware & CORS Header Bypass

**Location:** `Server/Program.cs` (lines 766-800)
**Antiforgery Call:** `app.UseAntiforgery();` (line 923) - called but API routes rely on custom middleware
**Exceptions:** `MdmController.cs` and `SelfServiceAppsController.cs` use `[IgnoreAntiforgeryToken]`

**Finding:** The CSRF validation middleware checks for `X-Requested-With: XMLHttpRequest`, and also skips validation if `ApiKeyHeaderName` or `ExpiringTokenHeaderName` is merely *present* (regardless of whether the header value is valid):
```csharp
if (!context.Request.Headers.TryGetValue("X-Requested-With", out var requestWith) || 
    !string.Equals(requestWith.ToString(), "XMLHttpRequest", StringComparison.OrdinalIgnoreCase))
{
    if (!context.Request.Headers.ContainsKey(Zepwire.Shared.AppConstants.ApiKeyHeaderName) &&
        !context.Request.Headers.ContainsKey(Zepwire.Shared.ExpiringTokenHeaderName))
    {
        context.Response.StatusCode = (int)HttpStatusCode.BadRequest;
        await context.Response.WriteAsync("Bad Request - CSRF validation failed. Missing X-Requested-With header.");
        return;
    }
}
```

**Impact:** Combined with `TrustedOriginPolicy` using `.AllowAnyHeader()`, `.AllowCredentials()`, and unconditionally whitelisting `localhost:3000`, `5173`, and `5174`, any malicious page on those local origins (or any attacker able to set custom headers) can send credentialed cross-origin API requests.

**Recommendation:** Use ASP.NET Core Antiforgery Token middleware properly for cookie-authenticated endpoints, restrict CORS to `builder.Environment.IsDevelopment()` for dev origins, and avoid bypassing CSRF checks on unvalidated header presence.

---

#### 8. SQLite Database Backup Files on Disk

**Location:** `Server/` and `Server/Backups/` directories
**Files Found:** `Server/Zepwire.db` (942KB), `Server/Zepwire.db.bak` (516KB), `Server/Zepwire.db.bak-shm` (32KB), `Server/Zepwire.db.bak-wal` (0 bytes), `Server/Backups/Zepwire_2026-12-07_16-50-10.db`
**Gitignore:** Untracked by git, though historical commits should be verified

**Finding:** Multiple backup files exist in the repository:
- `Zepwire.db.bak` (516KB)
- `Zepwire.db.bak-shm` (32KB)
- `Zepwire.db.bak-wal` (0 bytes)

The `.gitignore` correctly excludes these, but they may have been committed historically.

**Impact:** Database files may contain sensitive user data, device information, and session tokens if previously committed.

**Recommendation:** Ensure all `.db*` files are in `.gitignore`. Consider adding a `git filter-repo` or `BFG` cleanup to remove historical blobs containing database files.

---

### ⚠️ MEDIUM SEVERITY (Additional)

#### 9. RunAs Privilege in Script Execution

**Location:** `Agent/Services/ExternalScriptingShell.cs` (line 55, Verb="RunAs")
**Default True In:** `Server/API/ScriptsApiController.cs` (line 164); `Server/API/ScheduledTasksController.cs` (line 247)
**Hub Defaults:** `Server/Hubs/CircuitConnection.cs`, `ViewerHub.cs`, `AgentHub.cs` all default `runAsSystem = true`
**Process Creation:** `Desktop.Native/Windows/Win32Interop.cs` - `CreateInteractiveUserProcess` and `CreateInteractiveSystemProcess` use winlogon/explorer tokens

**Finding:** Scripts can be executed with elevated privileges via `runAsSystem` parameter:
```csharp
var psi = new ProcessStartInfo(shellProcessName)
{
    WindowStyle = ProcessWindowStyle.Hidden,
    Verb = "RunAs",
    UseShellExecute = false,
    // ...
};
```

The `RunScriptRequest` in `ScriptsApiController.cs` defaults to `runAsSystem = true`:
```csharp
public bool RunAsSystem { get; set; } = true;
```

**Impact:** Scripts run with administrative/system privileges, enabling privilege escalation if a malicious script is created or an admin account is compromised.

**Recommendation:** Require explicit opt-in for system-level execution. Implement approval workflow for scripts requiring elevated privileges.

---

#### 10. No Input Validation on Script Content

**Location:** `Shared/Entities/SavedScript.cs` (line 12 - Content property has no StringLength)
**Shell Types:** `ScriptingShell` enum supports PSCore, WinPS, CMD, Bash - all can execute arbitrary commands
**Execution Path:** `Agent/Services/ScriptExecutor.cs` → `ScriptingShellFactory` → `ExternalScriptingShell`/`PsCoreShell`
**Expiration:** `AppConstants.ScriptRunExpirationMinutes = 30` (used in `ExpiringTokenService`)

**Finding:** Script content (`Content` property) has no size limits or validation:
```csharp
[StringLength(5000)]  // This is on Name, not Content!
public string? Content { get; set; }
```

The `ScriptingShell` enum supports multiple shell types including `PSCore` (PowerShell Core), which can execute arbitrary commands.

**Impact:** Unlimited script size and content could lead to DoS or code injection if combined with other vulnerabilities.

**Recommendation:** Add validation for script size limits, implement a sandbox or allowlist for permitted commands, and add content scanning for dangerous patterns.

---

#### 11. HTTP by Default in Development Configuration

**Location:** `Server/Program.cs`

**Finding:** Cookie security settings use different policies in development:
```csharp
options.Cookie.SecurePolicy = builder.Environment.IsDevelopment()
    ? CookieSecurePolicy.SameAsRequest
    : CookieSecurePolicy.Always;
```

**Impact:** In development mode, cookies can be transmitted over HTTP, potentially exposing session tokens.

**Recommendation:** While this is common practice, ensure production deployments always use HTTPS with HSTS enabled.

---

#### 12. Unsigned Manifest Plist Reflection (`[AllowAnonymous]`)

**Location:** `Server/API/MdmController.cs` (`GetSoftwareManifest`, lines 677-710)

**Finding:** `/api/Mdm/manifest/{token}.plist` is `[AllowAnonymous]` and decodes an unsigned base64 JSON `token` from the URL path directly into an XML plist (`BuildSoftwareManifestPlist`).

**Impact:** Unauthenticated callers can use the server to reflect arbitrary package URLs and metadata in signed-origin XML plist responses.

**Recommendation:** Sign or HMAC-protect the manifest token (or store manifest metadata server-side keyed by a random ID) and validate `PkgUrl` against allowed schemes/hosts.

---

#### 13. Unauthenticated, Unthrottled Support Request Endpoint

**Location:** `Server/API/PublicSupportController.cs` (lines 9-38)

**Finding:** `PublicSupportController` is decorated with `[AllowAnonymous]` and has no `[EnableRateLimiting]` attribute. It looks up `deviceId` and returns `404 NotFound` vs `200 OK` while sending organization alerts/emails.

**Impact:** Enables unauthenticated `deviceId` enumeration and email/alert flooding against organizations.

**Recommendation:** Add strict rate limiting (`[EnableRateLimiting]`) and CAPTCHA/proof-of-work or signed device tokens, and return a uniform response where possible.

---

## LOW SEVERITY ITEMS

#### 14. Potentially Sensitive Headers in HTTP Logging

**Location:** `Server/Program.cs`

**Finding:** HTTP logging includes forwarded headers:
```csharp
options.RequestHeaders.Add("X-Forwarded-For");
options.RequestHeaders.Add("X-Forwarded-Proto");
options.RequestHeaders.Add("X-Original-For");
```

**Impact:** May log client IP addresses and internal network information.

**Recommendation:** Ensure logs are protected and rotated appropriately. Consider omitting sensitive headers in production.

---

#### 15. Large Allowances for Body & SignalR Message Size

**Location:** `Server/Program.cs` (lines 429, 468-477); `Shared/AppConstants.cs` (line 16)

**Finding:** Request body limits are set to 5 GB (`AppConstants.MaxUploadFileSize = 5_368_709_120`, though a comment in `Program.cs` still says 2 GB), and SignalR `MaximumReceiveMessageSize` is set to 8 GB (`8_000_000_000`).
```csharp
options.MaximumReceiveMessageSize = 8_000_000_000; // Allow large files (up to 5GB base64 encoded)
options.ValueLengthLimit = int.MaxValue;
options.MultipartBodyLengthLimit = Zepwire.Shared.AppConstants.MaxUploadFileSize; // 5 GB
```

**Impact:** Memory exhaustion / DoS attacks through large file uploads or oversized SignalR frames.

**Recommendation:** Implement request size quotas and streaming uploads for large files.

---

#### 16. Device Access Validation Missing on `MdmController`

**Location:** `Server/Auth/ValidateDeviceAccessAttribute.cs`; `Server/API/MdmController.cs`

**Finding:** `ValidateDeviceAccessAttribute` is actively applied to 11 API controllers/actions (`DevicesController`, `EventLogsController`, `SecurityAuditController`, `RegistryController`, `NetworkDiagController`, `FileManagerController`, `ProcessesController`, `HardwareHealthController`, `ScheduledTasksController`, `ServicesController`, `SoftwareController`), **but is not applied to `MdmController`**.

**Impact:** While standard device endpoints enforce tenant/MSP hierarchy checks, `MdmController` lacks equivalent device-level tenant validation (see Finding #3).

**Recommendation:** Apply `[ValidateDeviceAccess]` or equivalent `OrganizationID` ownership checks to all `MdmController` device endpoints.

---

#### 17. Live Secrets in Local `docker-compose/.env`

**Location:** `docker-compose/.env`

**Finding:** `docker-compose/.env` on disk contains live `POSTGRES_PASSWORD` and `REDIS_PASSWORD` values. It is currently untracked by git.

**Recommendation:** Keep `docker-compose/.env` excluded from version control and rotate credentials if the file is ever shared or backed up insecurely.

---

## Security Controls Present

### ✅ Implemented Strengths

| Control | Implementation |
|---------|---------------|
| Password Policy | 12+ chars, requires uppercase, lowercase, digit, non-alphanumeric |
| Account Lockout | 5 failed attempts → 15 min lockout |
| Rate Limiting | Login (5/min), Scripts (60/min), File Upload (20/min), Remote Control (30/min), RTC (100/min) |
| Two-Factor Authentication | Supported for organization admins (per-org and global settings) |
| CSRF Protection | Custom header validation (needs improvement - see Finding #5) |
| CORS | Restrictive policy with configurable origins (but see Finding #4) |
| HSTS | Enabled in production |
| Security Headers | X-Frame-Options, X-Content-Type-Options, CSP, Referrer-Policy, Permissions-Policy |
| Antiforgery | Configured but middleware usage incomplete |
| API Key Encryption | Tokens hashed with ASP.NET Core PasswordHasher (PBKDF2) |
| Token Expiration | API tokens support expiration dates; ExpiringTokenService uses 30-min TTL for scripts, 1-min for OTP |
| Request Logging | Correlation IDs for audit trails; PII masking in logs (passwords, tokens, secrets, keys) |
| Data Protection | Redis-backed keys for multi-instance deployments |
| Session Revocation | BloomFilter-based revocation service |
| Distributed Ticket Store | Redis-backed for multi-instance cookie decryption |
| RBAC System | 8 roles with granular permissions (28+ permission types) |
| CSPRNG | `RandomNumberGenerator.GetBytes()` used for all token generation |
| Health Check Isolation | LocalOnlyFilter restricts /api/HealthCheck to localhost |
| Forwarded Headers | ForwardLimit=2, KnownProxies configured for IP attribution |

### ⚠️ Controls with Gaps

| Control | Gap |
|---------|-----|
| CSRF | Custom X-Requested-With + unvalidated API/expiring header presence bypass; Antiforgery not integrated on API |
| CORS | Dev origins always allowed in production builds alongside `.AllowAnyHeader()` and `.AllowCredentials()` |
| API Key Scope | Defaults to `FullAccess` (`~0`), bypassing scope enforcement |
| Script Execution | `runAsSystem` defaults to `true`; no content validation |
| MDM Secrets | `PushCertPassword`, `IdentityCaPassword`, `FileVaultRecoveryKey`, `UnlockTokenBase64`, `ActivationLockBypassCode` stored in plaintext |
| MDM Authorization | Cross-tenant IDOR on `udid` endpoints; unauthenticated `CheckIn`/`ServerCheck` |
| Git Hygiene | `Agent/ConnectionInfo.json` is currently tracked in git with live token |
| Public Support | `PublicSupportController` lacks rate limiting and allows `deviceId` enumeration |

---

## Recommendations Summary

### Immediate Actions Required

1. **Untrack `Agent/ConnectionInfo.json` and rotate token** - Run `git rm --cached Agent/ConnectionInfo.json`, rotate the exposed `ServerVerificationToken`, and generate per-install on first run
2. **Fix Cross-Tenant IDOR in `MdmController`** - Enforce `device.OrganizationID` ownership checks (or `[ValidateDeviceAccess]`) on all `udid`-scoped endpoints
3. **Authenticate MDM protocol endpoints** - Require mTLS client certificate or `Mdm-Signature` verification on `/api/Mdm/checkin` and `/api/Mdm/server`, and validate enrollment instead of trusting `?orgId=`
4. **Encrypt all MDM secrets at rest** - Implement encryption for `PushCertPassword`, `IdentityCaPassword`, `FileVaultRecoveryKey`, `UnlockTokenBase64`, and `ActivationLockBypassCode`
5. **Remove CSRF & CORS bypasses** - Gate dev CORS origins behind `builder.Environment.IsDevelopment()`, remove the unvalidated header-presence bypass in `Program.cs`, and use proper Antiforgery / `SameSite` protections

### Short-term Improvements

6. **Sign/HMAC manifest tokens** - Protect `/api/Mdm/manifest/{token}.plist` against unauthenticated plist reflection
7. **Rate-limit `PublicSupportController`** - Add `[EnableRateLimiting]` and prevent `deviceId` enumeration / alert spam
8. **Add API key scope enforcement** - Avoid defaulting new tokens to `ApiTokenScope.FullAccess`
9. **Add input validation and size limits for scripts** (`Content` property, allowed commands) and lower SignalR/upload limits where possible
10. **Implement approval workflow for system-level script execution** (`runAsSystem` should default `false`)
11. **Ensure database backups are never committed** - Keep `Server/*.db*` and `Server/Backups/` untracked and audit git history if needed

### Long-term Security Enhancements

9. **Implement secrets management** - Use Azure Key Vault, HashiCorp Vault, or AWS Secrets Manager
10. **Add script sandboxing** - Implement command allowlist/whitelist for script execution
11. **Implement audit logging** - Enhanced logging of security-relevant events
12. **Security headers audit** - Review CSP for any unsafe-inline usage (currently required for styles)
13. **Consider HSM for MDM certificate storage** - Hardware security module for production deployments

---

## Compliance Considerations

This application handles:
- Device fingerprints and hostnames (PII)
- User credentials and API keys
- Potentially sensitive corporate data via remote control
- Apple MDM certificates and device management secrets

Organizations using this platform should consider:
- **GDPR**: Data retention and deletion requirements
- **HIPAA**: Remote control of medical devices requires additional safeguards
- **SOC 2**: Control over administrative access and audit trails

---

## Conclusion

Zepwire implements many good security controls for an RMM platform, including strong password policies, rate limiting, and proper authentication mechanisms. However, the storage of encryption keys and MDM certificates in plaintext presents significant risk if the database is compromised. 

The application follows security best practices for:
- Authentication and authorization
- API security with token-based access
- Network security with HSTS and secure cookies

Areas requiring immediate attention:
1. Encryption of sensitive data at rest
2. Proper CSRF protection implementation
3. Development configuration leakage into production

---

*Report generated by security analysis of the Zepwire codebase.*