# Security Review Report - Additional Findings

**Generated:** December 8, 2026  
**Project:** Zepwire (Remote Monitoring & Management platform)  
**Related Report:** SECURITY_REPORT.md

---

## Executive Summary

This report supplements the existing SECURITY_REPORT.md with **additional security gaps** identified during a thorough code review. While the original report covered several critical findings (MDM plaintext storage, CSRF issues, CORS misconfig), these additional findings reveal more severe and previously uncovered vulnerabilities:

- **4 HIGH severity issues** not mentioned in the original report
- **8 MEDIUM severity issues** requiring attention
- Multiple critical configuration and authentication gaps

---

## Additional Security Findings

### 🟠 HIGH Severity

#### 1. Unconditional TLS Certificate Validation Bypass

**File:** `Agent/Services/ScriptExecutor.cs:151-153`  
**Also:** `Agent/Program.cs:157-159`, `Desktop.Shared/Services/DesktopHubConnection.cs:609-616`, `Desktop.UI/App.axaml.cs:169`

**Problem:** The agent and desktop clients unconditionally bypass TLS certificate validation using `DangerousAcceptAnyServerCertificateValidator` and certificate callback that always returns `true`. This is only guarded by `#if DEBUG` in `AgentHubConnection.cs:1017-1020` but NOT in other HTTP client initializers.

**Impact:** Man-in-the-middle attacks can intercept all agent-server communication, steal API keys, expiring tokens, and inject malicious scripts/commands.

**Recommended Fix:**
```csharp
// Wrap all TLS bypass with DEBUG condition:
#if DEBUG
    httpClientHandler.ServerCertificateCustomValidationCallback = (sender, cert, chain, errors) => true;
#endif
```

---

#### 2. API Tokens Default to FullAccess Scope

**File:** `Shared/Entities/ApiToken.cs:43`  
**Also:** `Server/Auth/ApiAuthorizationFilter.cs:272`

**Problem:** New API tokens default to `ApiTokenScope.FullAccess` which explicitly bypasses all scope enforcement:
```csharp
public ApiTokenScope Scope { get; set; } = ApiTokenScope.FullAccess;
```

The scope check in `ApiAuthorizationFilter.cs:272` skips validation for FullAccess tokens.

**Impact:** Any authenticated user can create a token that bypasses all scoped API restrictions, leading to privilege escalation.

**Recommended Fix:** Default to `ApiTokenScope.None` or require explicit scope selection on token creation.

---

#### 3. Server Admin API Keys Can Access All Tenants

**File:** `Server/Auth/ValidateDeviceAccessAttribute.cs:73-81`

**Problem:** The validation logic grants server admin API keys the ability to access ANY device from ANY organization:

```csharp
if (isServerAdminOrg && apiToken.Scope == ApiTokenScope.FullAccess)
{
    if (await db.Devices.AnyAsync(d => d.ID == deviceId))  // Checks ANY device, not just org devices
    {
        await next();
        return;
    }
}
```

**Impact:** A FullAccess API key in the default organization can access devices belonging to any tenant.

**Recommended Fix:** Server admin API keys should only access devices within their assigned tenant/org, or implement additional authentication factors for global access.

---

### 🟡 MEDIUM Severity

#### 4. Unapproved Public Registration with Elevated Roles

**File:** `Server/API/OrganizationManagementController.cs:RegisterUser`

**Problem:** The public registration flow allows users to specify `IsMsp=true` and instantly become MSP Administrators without any approval workflow. The `IsServerAdminApproved` property exists but is not used.

**Impact:** Unauthorized users can gain administrative privileges without verification.

**Recommended Fix:** Implement approval workflow for MSP/Administrator roles. Set `IsServerAdminApproved = false` for non-initial users.

---

#### 5. API Keys Bypass Role-Based Access Control

**File:** `Server/Auth/RequiresPermissionFilter.cs:86-96`

**Problem:** The filter explicitly allows API keys to bypass role validation:
```csharp
// API keys do not carry role information. They are authorized at the tab/path level
// by ApiAuthorizationFilter; let valid keys pass through here so existing API
// integrations keep working on non-administrative endpoints.
```

**Impact:** API keys can access data they shouldn't based on the scoped permissions model.

**Recommended Fix:** API keys should carry explicit scope information validated against requested actions.

---

#### 6. Missing Password Policy on Invite-Based Registration

**File:** `Server/Services/DataService.cs:CreateUser` and `OrganizationManagementController.cs:RegisterUser`

**Problem:** Users created via invite links are created with provided passwords without validation against password requirements.

**Impact:** Weak passwords can be set, compromising account security.

**Recommended Fix:** Enforce password complexity (12+ chars, uppercase, lowercase, digit, non-alphanumeric) for all user creation paths.

---

#### 7. API Key Storage Lacks Additional Hardening

**File:** `Server/Services/DataService.cs:GetApiKey` implementation

**Problem:** API keys use PBKDF2 hashing via PasswordHasher but without additional rate limiting on verification attempts or HMAC-based verification.

**Recommended Fix:** Implement additional rate limiting on API key validation and consider HMAC-based token verification.

---

#### 8. Agent URL Scheme Auto-Downgrade

**File:** `Agent/Services/ConfigService.cs:156-161` and `Agent/Program.cs`

**Problem:** The agent normalizes URLs, potentially downgrading HTTPS to HTTP:
```csharp
if (hostUri.Scheme.Equals("https", StringComparison.OrdinalIgnoreCase) && hostUri.Port == 5000)
{
    info.Host = $"http://{hostUri.Host}:5000";  // Downgrades to HTTP!
}
```

**Impact:** Configuration errors could silently downgrade security to HTTP.

**Recommended Fix:** Reject invalid URL schemes/ports instead of auto-correcting. Log warnings and fail to connect.

---

#### 9. Verification Tokens in URL Query Parameters

**File:** `Agent/Services/AgentHubConnection.cs:OnConnectedAsync`

**Problem:** Device verification tokens are passed via URL query parameters (`?token=...`) which can be logged in server access logs, proxy logs, and monitoring tools.

**Impact:** Token exposure through log analysis.

**Recommended Fix:** Use Authorization headers or a more secure token transmission mechanism.

---

#### 10. No Script Content Validation or Sandboxing

**File:** `Agent/Services/ScriptExecutor.cs:152`, `Shared/Entities/SavedScript.cs`

**Problem:** Scripts can contain arbitrary commands (PowerShell, Bash, CMD) without any allowlist or sandbox validation. Combined with `runAsSystem=true` default, this creates significant attack surface.

**Impact:** Malicious script execution with elevated privileges.

**Recommended Fix:** Implement command allowlist, require opt-in for system-level execution, add content scanning.

---

#### 11. Plaintext Temporary Password Storage

**File:** `Shared/Entities/ZepwireUser.cs:21`

**Problem:** Temporary passwords are stored in plaintext without hashing or proper expiration enforcement.

**Impact:** If database is compromised, all temporary passwords are exposed.

**Recommended Fix:** Hash temporary passwords, implement automatic clearing after first use.

---

#### 12. Trusting User-Provided X-OrganizationId Header

**File:** `Server/Services/DataService.cs` and `Server/Auth/ApiAuthorizationFilter.cs`

**Problem:** The `X-OrganizationId` header can be manipulated for unauthorized cross-tenant data access.

**Impact:** Potential unauthorized access to other tenants' data.

**Recommended Fix:** Validate that the header matches authenticated user's actual tenant, or add additional verification for cross-tenant access.

---

## Summary Table

| # | Severity | File | Lines | Vulnerability | Confidence |
|---|----------|------|-------|---------------|------------|
| 1 | 🔴 CRITICAL | Agent/Services/ScriptExecutor.cs | 151-153 | Unconditional TLS bypass in production | 10/10 |
| 2 | 🟠 HIGH | Shared/Entities/ApiToken.cs | 43 | API tokens default to FullAccess | 9/10 |
| 3 | 🟠 HIGH | Server/Auth/ValidateDeviceAccessAttribute.cs | 73-81 | Server admin API keys access all tenants | 9/10 |
| 4 | 🟠 HIGH | Server/API/OrganizationManagementController.cs | N/A | Unapproved elevated role assignment | 9/10 |
| 5 | 🟡 MEDIUM | Server/Auth/RequiresPermissionFilter.cs | 86-96 | API keys bypass RBAC checks | 8/10 |
| 6 | 🟡 MEDIUM | Server/Services/DataService.cs | N/A | Missing password policy on invite flow | 8/10 |
| 7 | 🟡 MEDIUM | Server/Services/DataService.cs | N/A | API key verification hardening needed | 9/10 |
| 8 | 🟡 MEDIUM | Agent/Services/ConfigService.cs | 156-161 | URL auto-downgrade to HTTP | 8/10 |
| 9 | 🟡 MEDIUM | Agent/Services/AgentHubConnection.cs | N/A | Tokens in URL query params | 8/10 |
|10 | 🟡 MEDIUM | Agent/Services/ScriptExecutor.cs | 152 | No script sandbox/allowlist | 8/10 |
|11 | 🟡 MEDIUM | Shared/Entities/ZepwireUser.cs | 21 | Plaintext temp password storage | 7/10 |
|12 | 🟡 MEDIUM | Server/Auth/ApiAuthorizationFilter.cs | N/A | Trusted user-provided org header | 8/10 |

---

## Combined Findings from Both Reports

### Already Documented in SECURITY_REPORT.md:
1. Plaintext storage of MDM certificates and passwords
2. FileVault recovery keys stored in plaintext
3. ConnectionInfo.json containing live credentials
4. Debug/dev ports in CORS policy for production
5. CSRF bypass via X-Requested-With header
6. SQLite database backup files
7. RunAs privilege in script execution (runAsSystem defaults to true)
8. No input validation on script content
9. HTTP by default in development configuration

### New Findings (This Report):
1. **CRITICAL**: Unconditional TLS certificate validation bypass in production
2. **HIGH**: API tokens default to FullAccess scope
3. **HIGH**: Server admin API keys can access all tenants' devices
4. **HIGH**: Unapproved public registration with elevated roles
5. **MEDIUM**: API keys bypass RBAC checks
6. **MEDIUM**: Missing password policy on invite-based registration
7. **MEDIUM**: API key verification needs additional hardening
8. **MEDIUM**: Agent URL scheme auto-downgrade to HTTP
9. **MEDIUM**: Verification tokens in URL query parameters
10. **MEDIUM**: No script content validation or sandboxing
11. **MEDIUM**: Plaintext temporary password storage
12. **MEDIUM**: Trusted user-provided X-OrganizationId header

---

## Recommendations Summary

### Immediate Actions Required

1. **Fix TLS bypass** - Wrap certificate validation bypass with `#if DEBUG`
2. **Fix API token scope** - Default to `None` instead of `FullAccess`
3. **Fix cross-tenant access** - Restrict server admin API keys to their tenant
4. **Implement approval workflow** - Require approval for MSP/Administrator roles

### Short-term Improvements

5. **API key RBAC enforcement** - Ensure API keys carry scope for validation
6. **Password policy on invite** - Enforce complexity on all user creation
7. **URL validation** - Reject invalid scheme/port instead of auto-correct
8. **Token transmission** - Use headers instead of URL parameters
9. **Script sandboxing** - Implement allowlist and require opt-in for system execution
10. **Temp password storage** - Hash and auto-clear after use
11. **Header validation** - Verify X-OrganizationId against authenticated user

---

*Report compiled from comprehensive security analysis of the Zepwire codebase.*