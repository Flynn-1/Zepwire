# Empirical Security Challenge & Stress-Test Analysis

**Assessor**: Challenger 2 (teamwork_challenger)  
**Target Documents**:
1. `/Users/sam/Documents/zepwire/SECURITY_VERIFICATION_REPORT.md` (Worker 1)
2. `/Users/sam/Documents/zepwire/REMEDIATION_IMPLEMENTATION_PLAN.md` (Worker 1)
**Codebase**: Zepwire Enterprise Remote Monitoring & Management (RMM) v7.8.0  
**Date**: 2026-11-01  
**Working Directory**: `/Users/sam/Documents/zepwire/.agents/teamwork/challenger_2`  

---

## 1. Challenge Summary

**Overall Risk Assessment**: **HIGH**

While `SECURITY_VERIFICATION_REPORT.md` and `REMEDIATION_IMPLEMENTATION_PLAN.md` correctly confirmed all 11 vulnerability findings from the initial audit report and provided strong foundational remediations, our adversarial stress-testing identified **critical architectural flaws, security bypasses, and syntax/semantic defects** in the proposed remediation code and test suites:

1. **Multi-Tenant Filter Vulnerabilities & MSP Incompatibility**:
   - `ValidateDeviceAccessFilter` introduces a **direct authentication bypass via ambient header injection** (`Request.Headers["OrganizationID"]`) if executed on any endpoint where `ApiAuthorizationFilter` is omitted or uninvoked.
   - The filter **breaks MSP Parent-Child organization access for all API keys** by restricting checks strictly to `d.OrganizationID == orgId`.
   - The filter **blocks Server Admin API keys** from performing cross-tenant management.
2. **Attended Remote Control PIN Mechanism Deficiencies**:
   - The proposed 6-digit companion PIN is **vulnerable to online brute-force attacks over persistent SignalR WebSockets** due to the complete lack of attempt tracking, lockout thresholds, or rate limiting (crackable in $\approx$15 minutes).
   - The mechanism suffers from **session fixation and static credential reuse**: the PIN is never consumed or rotated upon viewer connection, and attended sessions are explicitly excluded from server cache eviction.
   - Attended sessions **completely lack tenant demarcation**, allowing any technician on a multi-tenant instance to attach to any other organization's attended sessions once the PIN is guessed.
3. **Syntactic and Semantic Compilation Failures in Proposed Code & Tests**:
   - **Invalid ASP.NET Core `Forbid(string)` usage**: Passing error messages into `Forbid(...)` treats the message as an `authenticationScheme`, throwing `InvalidOperationException` at runtime.
   - **Type cast failure in tests**: `Unauthorized("...")` returns `UnauthorizedObjectResult`, causing `as UnauthorizedResult` in unit tests to evaluate to `null` and fail assertions.
   - **Non-existent API methods**: The proposed `ClientDownloadsController` remediation invokes `_dataService.GetOrganization(...)`, which does not exist in `IDataService` (the actual method is `GetOrganizationById(...)`, returning `Result<Organization>`).
   - **Missing test scaffolding & broken symbol references**: In `LoginControllerTests`, `CompleteAdminPasswordSetupRequest` is an unqualified inner class, `_testData.ServerAdmin` does not exist on `TestData`, and `TestData.DefaultPassword` does not exist.

---

## 2. In-Depth Challenges

---

### Challenge 1: Multi-Tenant Filter Header Injection & MSP Breakage [HIGH]

* **Target Proposal**: `REMEDIATION_IMPLEMENTATION_PLAN.md` Section 3.2.4 & Section 6.1 (`ValidateDeviceAccessFilter`)
* **Target Files**:
  - `Server/Auth/ValidateDeviceAccessAttribute.cs` (Proposed)
  - `Server/Auth/ApiAuthorizationFilter.cs:28-30, 151-252`
  - `Server/Services/DataService.cs:1044-1063`

#### Assumption Challenged
The implementation plan assumes that inspecting `http.Request.Headers["OrganizationID"]` in `ValidateDeviceAccessFilter` is a secure and sufficient mechanism for authenticating API key callers and enforcing multi-tenant boundaries across the 10 device management controllers.

#### Attack Scenario 1: Ambient Header Injection Authentication Bypass
1. In `ValidateDeviceAccessFilter`:
   ```csharp
   // 2. API Key authentication via OrganizationID header
   if (http.Request.Headers.TryGetValue("OrganizationID", out var orgHeader) && 
       !string.IsNullOrWhiteSpace(orgHeader))
   {
       var orgId = orgHeader.ToString();
       using var db = _dbFactory.GetContext();
       var hasAccess = db.Devices.Any(d => d.ID == deviceId && d.OrganizationID == orgId);
       if (!hasAccess)
       {
           context.Result = new NotFoundObjectResult("Device not found or access denied.");
           return;
       }

       await next();
       return;
   }
   ```
2. Notice that `ValidateDeviceAccessFilter` implements `IAsyncActionFilter`.
3. If an action or controller carries `[ValidateDeviceAccess]` without `[ServiceFilter(typeof(ApiAuthorizationFilter))]` (or if an action carries `[AllowAnonymous]`, or if filter ordering is altered), an unauthenticated external attacker can send:
   ```http
   GET /api/SecurityAudit/target-device-guid/recovery-key HTTP/1.1
   Host: rmm.target.corp
   OrganizationID: target-org-guid
   ```
4. `http.User.Identity?.IsAuthenticated` evaluates to `false`.
5. Branch 2 evaluates: `http.Request.Headers.TryGetValue("OrganizationID", out var orgHeader)`.
6. Because the client provided `OrganizationID: target-org-guid`, and `target-device-guid` belongs to `target-org-guid`, `db.Devices.Any(...)` evaluates to **`true`**!
7. The unauthenticated caller completely bypasses authentication and receives the sensitive BitLocker recovery key!
8. **Root Cause**: Passing security state between filters using ambient, mutable HTTP request headers is an architectural anti-pattern.

#### Attack Scenario 2: MSP Parent-Child Organization API Key Breakage
1. In standard Managed Service Provider (MSP) operations, an MSP creates an API key at the Parent Organization level to run automated maintenance, compliance scans, and monitoring across all their customer tenants (Child Organizations).
2. When the automation tool queries `GET /api/Processes/{deviceId}` where `{deviceId}` belongs to a child organization:
   - `ApiAuthorizationFilter` validates the MSP parent API key and sets `OrganizationID = <msp-parent-org-guid>`.
   - `ValidateDeviceAccessFilter` runs:
     `var hasAccess = db.Devices.Any(d => d.ID == deviceId && d.OrganizationID == orgId);`
   - Because `device.OrganizationID` is `<child-org-guid>`, while `orgId` is `<msp-parent-org-guid>`, `device.OrganizationID == orgId` evaluates to **`false`**!
3. The MSP automation call fails with `404 Not Found`!
4. Contrasting with `DataService.DoesUserHaveAccessToDevice` (lines 1056–1057):
   ```csharp
   device.OrganizationID == zepwireUser.OrganizationID ||
   (zepwireUser.IsAdministrator && dbContext.Organizations.Any(o => o.ID == device.OrganizationID && o.ParentOrganizationId == zepwireUser.OrganizationID))
   ```
   `DataService` explicitly supports MSP parent-child organization access for administrators, but `ValidateDeviceAccessFilter` completely omitted this logic for API keys!

#### Attack Scenario 3: Server Admin API Key Invalidation
1. If the Root Server Administrator or a Server Admin issues an API key with `ApiTokenScope.FullAccess` to perform platform-wide maintenance, `ValidateDeviceAccessFilter` still forces `d.OrganizationID == orgId`.
2. The Server Admin API key is completely locked out of managing devices across customer tenants.

#### Blast Radius
- High risk of total authentication bypass on any controller where `ValidateDeviceAccessFilter` is decoupled from `ApiAuthorizationFilter`.
- Immediate production breakage of all MSP parent-child automation pipelines and third-party integrations using API keys.

#### Mitigation
1. **Never read `Request.Headers["OrganizationID"]` for authorization**. Store validated API key authentication state in `HttpContext.Items["ApiToken"]` or add an `OrganizationID` claim to a synthesized `ClaimsPrincipal`.
2. In `ValidateDeviceAccessFilter`, evaluate access via `IDataService`:
   ```csharp
   public class ValidateDeviceAccessFilter : IAsyncActionFilter
   {
       private readonly string _routeParameterName;
       private readonly IDataService _dataService;
       private readonly IAppDbFactory _dbFactory;

       public ValidateDeviceAccessFilter(string routeParameterName, IDataService dataService, IAppDbFactory dbFactory)
       {
           _routeParameterName = routeParameterName;
           _dataService = dataService;
           _dbFactory = dbFactory;
       }

       public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
       {
           if (!context.ActionArguments.TryGetValue(_routeParameterName, out var deviceIdObj) || 
               deviceIdObj is not string deviceId || string.IsNullOrWhiteSpace(deviceId))
           {
               if (!context.RouteData.Values.TryGetValue(_routeParameterName, out var routeVal) || 
                   routeVal is not string rStr || string.IsNullOrWhiteSpace(rStr))
               {
                   context.Result = new BadRequestObjectResult("Device ID is required.");
                   return;
               }
               deviceId = rStr;
           }

           var http = context.HttpContext;

           // 1. Session-authenticated user
           if (http.User.Identity?.IsAuthenticated == true)
           {
               var userResult = await _dataService.GetUserByName(http.User.Identity.Name ?? string.Empty);
               if (!userResult.IsSuccess || userResult.Value == null || 
                   !_dataService.DoesUserHaveAccessToDevice(deviceId, userResult.Value))
               {
                   context.Result = new NotFoundObjectResult("Device not found or access denied.");
                   return;
               }

               await next();
               return;
           }

           // 2. Validated API Key from HttpContext.Items (Populated exclusively by ApiAuthorizationFilter)
           if (http.Items.TryGetValue("ValidatedApiToken", out var tokenObj) && tokenObj is ApiToken apiToken)
           {
               using var db = _dbFactory.GetContext();
               
               // Server Admin API Key / FullAccess check
               var isServerAdminOrg = await db.Organizations
                   .AnyAsync(o => o.ID == apiToken.OrganizationID && o.IsDefault);

               if (isServerAdminOrg && apiToken.Scope == ApiTokenScope.FullAccess)
               {
                   if (await db.Devices.AnyAsync(d => d.ID == deviceId))
                   {
                       await next();
                       return;
                   }
               }

               // Standard & MSP Parent-Child Tenant Isolation check
               var hasAccess = await db.Devices.AnyAsync(d => 
                   d.ID == deviceId && 
                   (d.OrganizationID == apiToken.OrganizationID || 
                    db.Organizations.Any(o => o.ID == d.OrganizationID && o.ParentOrganizationId == apiToken.OrganizationID)));

               if (!hasAccess)
               {
                   context.Result = new NotFoundObjectResult("Device not found or access denied.");
                   return;
               }

               await next();
               return;
           }

           context.Result = new UnauthorizedResult();
       }
   }
   ```

---

### Challenge 2: Attended Remote Control Online Brute-Force & Session Fixation [HIGH]

* **Target Proposal**: `REMEDIATION_IMPLEMENTATION_PLAN.md` Section 4.2 (`DesktopHub` & `ViewerHub`)
* **Target Files**:
  - `Server/Hubs/DesktopHub.cs:73-90`
  - `Server/Hubs/ViewerHub.cs:508-525`
  - `Server/Services/RemoteControlSessionCache.cs:107-143`
  - `Server/Models/RemoteControlSession.cs`

#### Assumption Challenged
The implementation plan assumes that appending a 6-digit companion PIN (`RandomNumberGenerator.GetInt32(100_000, 1_000_000)`) to the 9-digit attended session ID is sufficient to prevent session hijacking without implementing attempt rate-limiting, lockout, or session rotation.

#### Attack Scenario 1: Online Brute-Force over WebSocket Connection
1. A 6-digit PIN has exactly $900,000$ possible values ($100,000$ to $999,999$).
2. In `ViewerHub.SendScreenCastRequestToDevice`:
   ```csharp
   if (string.IsNullOrWhiteSpace(accessKey) || 
       !CryptographicOperations.FixedTimeEquals(
           Encoding.UTF8.GetBytes(session.AccessKey), 
           Encoding.UTF8.GetBytes(accessKey)))
   {
       _logger.LogWarning("Access key mismatch for remote session {SessionId}.", sessionId);
       return Result.Fail("Invalid session credentials.");
   }
   ```
3. There is **no attempt counter** on `session`.
4. There is **no maximum attempt lockout threshold**.
5. There is **no rate limiter** or cooldown period on `SendScreenCastRequestToDevice`.
6. An attacker establishes a SignalR WebSocket connection to `/hubs/viewer`. Over a single multiplexed TCP connection without HTTP header overhead, an attacker can transmit $500$ to $1,000$ method invocations per second.
7. Mathematical search time:
   $$\text{Attempts for 50\% probability} = 450,000$$
   $$\text{Time at 500 req/sec} = \frac{450,000}{500} = 900\text{ seconds (15 minutes)}$$
8. When an end-user starts an attended session and waits for a technician, an automated attacker targeting that session ID can brute-force the PIN in under 15 minutes!

#### Attack Scenario 2: Session Fixation & Static Credential Reuse
1. In `DesktopHub.cs`, `GetSessionID()` generates `sessionId` and `AccessKey`.
2. These credentials remain static in `_sessionCache` for the lifetime of the desktop connection.
3. If a legitimate technician connects, resolves an issue, and disconnects, `SessionInfo.AccessKey` is **not rotated or invalidated**.
4. An eavesdropper or intermediate party who observed the 6-digit PIN can connect at a later time and request screen streaming as long as the end-user leaves the support client open.
5. In `RemoteControlSessionCache.cs:116`:
   ```csharp
   if (session.Value.Mode is RemoteControlMode.Unattended or RemoteControlMode.Unknown &&
       session.Value.ViewerList.Count == 0 &&
       session.Value.Created < cutoff)
   ```
   **Attended sessions are explicitly excluded from automatic expiration cleanup!** Old attended sessions remain in cache indefinitely until server reboot or client disconnect.

#### Attack Scenario 3: Missing Tenant Demarcation on Attended Sessions
1. In `DesktopHub.cs:197-203`:
   ```csharp
   public Task ReceiveAttendedSessionInfo(string machineName)
   {
       SessionInfo.DesktopConnectionId = Context.ConnectionId;
       SessionInfo.StartTime = DateTimeOffset.Now;
       SessionInfo.MachineName = machineName;
       return Task.CompletedTask;
   }
   ```
   Attended sessions do not record `SessionInfo.OrganizationId`.
2. Any authenticated user from *any* organization on a shared instance can connect to an attended session in *any other* organization if they know or guess the PIN.

#### Blast Radius
- Unauthorized desktop observation and mouse/keyboard injection on user endpoints.
- Total loss of confidentiality and integrity for ad-hoc attended support sessions.

#### Mitigation
1. **Failed Attempt Tracking & Lockout**:
   Add `FailedPinAttempts` to `RemoteControlSession`. If failed attempts reach 5, immediately evict `sessionId` from `_sessionCache`, notify the desktop client to generate a new PIN, and return `Result.Fail("Session locked due to excessive failed attempts.")`.
2. **Exponential Backoff / Rate Limiting**:
   Impose a progressive delay on failed attempts (e.g. 1s, 2s, 4s, 8s).
3. **One-Time PIN Consumption**:
   Upon the first successful viewer handshake, transition `session.AccessKey` to an internal established state or rotate it so subsequent connections cannot reuse the initial onboarding PIN.
4. **Session TTL for Attended Sessions**:
   Update `RemoteControlSessionCache.RemoveExpiredSessions` to expire attended sessions with 0 viewers after 15 minutes.

---

### Challenge 3: Syntactic & Semantic Compilation Failures in Proposed Code & Tests [MEDIUM]

* **Target Proposal**: `REMEDIATION_IMPLEMENTATION_PLAN.md` Sections 2.1.4, 2.1.7, 2.2.4, 2.2.7, 3.1.7, 4.1.4, 4.1.7
* **Target Files**:
  - `Server/API/SelfServiceAppsController.cs` (lines 460, 473, 514)
  - `Tests/Server.Tests/SelfServiceAppsControllerTests.cs` (lines 582–624)
  - `Server/API/ClientDownloadsController.cs` (lines 1489–1490)
  - `Tests/Server.Tests/LoginControllerTests.cs` (lines 286, 294, 308, 322–324)
  - `Tests/Server.Tests/AgentHubTests.cs` (lines 972, 982)

#### 1. Invalid `Forbid(string)` Overload in Controller Code
- **Proposed Lines 460, 473, 514**:
  `return Forbid("Access denied to target device.");`
- **Defect**: In ASP.NET Core `ControllerBase`, the `Forbid(string)` overload accepts `string authenticationScheme`, NOT an error message.
- **Runtime Failure**: When executed, ASP.NET Core's security pipeline attempts to look up an `IAuthenticationHandler` registered under the scheme `"Access denied to target device."`. This fails with:
  `System.InvalidOperationException: No authentication handler is registered for the scheme 'Access denied to target device.'. The registered schemes are: Identity.Application, Identity.External, ...`
- **Correction**: Use `StatusCode(StatusCodes.Status403Forbidden, "Access denied to target device.")` or `Forbid()`.

#### 2. Test Assertion Failure on `Unauthorized("...")`
- **Proposed Lines 443, 502**:
  `return Unauthorized("Authentication is required.");`
- **Proposed Lines 599–602**:
  ```csharp
  var result = await controller.InstallApp(request) as UnauthorizedResult;
  Assert.IsNotNull(result, "Unauthenticated install request must return 401 Unauthorized.");
  ```
- **Defect**: Calling `Unauthorized(string)` returns an `UnauthorizedObjectResult`. `UnauthorizedObjectResult` derives from `ObjectResult`, NOT from `UnauthorizedResult` (which derives from `StatusCodeResult`).
- **Runtime Failure**: The `as UnauthorizedResult` cast evaluates to `null`. `Assert.IsNotNull(result)` throws an `AssertFailedException`.
- **Correction**: Cast to `UnauthorizedObjectResult` or check `(result as ObjectResult)?.StatusCode == StatusCodes.Status401Unauthorized`.

#### 3. Invocation of Non-Existent Method `_dataService.GetOrganization(...)`
- **Proposed Line 1489**:
  ```csharp
  var org = await _dataService.GetOrganization(parsedOrgGuid.ToString());
  if (org == null)
  ```
- **Defect**: `IDataService` does not declare `GetOrganization(string)`. The actual method is:
  `Task<Result<Organization>> GetOrganizationById(string organizationId);` (defined in `Server/Services/Domain/IOrganizationDataService.cs:23`).
- **Compilation Failure**: `CS1061: 'IDataService' does not contain a definition for 'GetOrganization'`. Furthermore, `GetOrganizationById` returns a `Result<Organization>`, so testing `if (org == null)` is semantically invalid; it must be `if (!orgResult.IsSuccess)`.

#### 4. Broken Scoping and Missing Properties in `LoginControllerTests`
- **Proposed Line 286**:
  `var request = new CompleteAdminPasswordSetupRequest`
  In `Server/API/LoginController.cs:426`, `CompleteAdminPasswordSetupRequest` is declared inside `LoginController`. It must be referenced as `LoginController.CompleteAdminPasswordSetupRequest`.
- **Proposed Line 288, 308, 322**:
  `Email = _testData.ServerAdmin.Email!`
  In `Tests/Server.Tests/TestData.cs`, `TestData` does NOT have a property named `ServerAdmin`. The existing admin user is `Org1Admin1`.
- **Proposed Line 323**:
  `var verifyOld = await _userManager.CheckPasswordAsync(user!, TestData.DefaultPassword);`
  In `TestData.cs`, there is no constant or static property `TestData.DefaultPassword`. Test users are initialized without a default password (`userManager.CreateAsync(user)`).

#### 5. Missing Test Helper Methods in `AgentHubTests`
- **Proposed Line 972, 982**:
  `var hub = CreateAgentHubWithExistingDevice("device-01", "LEGIT_TOKEN_123");`
  `using var db = GetAppDb();`
  Neither method exists in `Tests/Server.Tests/AgentHubTests.cs`. `AgentHubTests` uses `IoCActivator.ServiceProvider` and manual instantiation with Moq dependencies.

---

## 3. Stress-Test Results Summary Matrix

| Scenario / Hypothesis | Expected Behavior | Actual / Predicted Behavior | Empirical Verdict |
| :--- | :--- | :--- | :---: |
| **ST-1: ValidateDeviceAccessFilter with ambient Header Injection** | Unauthorized caller sending `OrganizationID` header must be rejected with 401. | Filter reads `Request.Headers["OrganizationID"]`, queries DB for device match, and grants access. | **FAIL (Vulnerable)** |
| **ST-2: MSP Parent-Child API Key Access** | MSP parent organization API key accessing child device must succeed. | Filter enforces `d.OrganizationID == orgId`, evaluates to false, and returns 404. | **FAIL (Broken Flow)** |
| **ST-3: Server Admin API Key Cross-Tenant Access** | Server Admin API key with `FullAccess` accessing tenant device must succeed. | Filter restricts check to `d.OrganizationID == orgId`, returning 404. | **FAIL (Broken Flow)** |
| **ST-4: Attended PIN Online Brute-Force** | Automated attempts guessing 6-digit PIN must trigger lockout after 5 attempts. | No attempt tracking or rate limiting; full keyspace searchable in $\approx$15 min over WebSocket. | **FAIL (Vulnerable)** |
| **ST-5: Attended Session Fixation & Replay** | PIN is consumed upon first viewer connection and attended sessions expire after TTL. | PIN remains static; multiple viewers can attach; attended sessions exempt from eviction. | **FAIL (Vulnerable)** |
| **ST-6: Attended Session Cross-Tenant Boundary** | Attended sessions validate viewer's tenant against device tenant. | `DesktopHub` leaves `OrganizationId` empty; any authenticated user across tenants can connect. | **FAIL (Vulnerable)** |
| **ST-7: `Forbid(string)` Runtime Execution** | Returns HTTP 403 Forbidden with custom error message. | Throws `InvalidOperationException: No authentication handler registered for scheme...` | **FAIL (Runtime Crash)** |
| **ST-8: `SelfServiceAppsControllerTests` Type Casting** | Casts result to `UnauthorizedResult` and asserts not null. | `Unauthorized("...")` yields `UnauthorizedObjectResult`; cast evaluates to null; test fails. | **FAIL (Test Failure)** |
| **ST-9: `_dataService.GetOrganization(...)` Compilation** | Compiles cleanly against `IDataService`. | Fails compilation (`CS1061: IDataService does not contain 'GetOrganization'`). | **FAIL (Compile Error)** |
| **ST-10: `LoginControllerTests` Scoping & TestData** | Compiles cleanly and tests password preservation. | Fails compilation on inner class scoping, `ServerAdmin`, and `DefaultPassword`. | **FAIL (Compile Error)** |

---

## 4. Unchallenged Areas

- **Finding 6 (TLS Validation Bypass)**: The proposed `#if DEBUG` preprocessor remediation is verified as architecturally correct, clean, and directly aligned with the existing pattern discovered at `Agent/Services/AgentHubConnection.cs:1017-1020`.
- **Finding 9 (HTML Encoding in PublicSupportController)**: The proposed `WebUtility.HtmlEncode` remediation across caller strings is standard and effective against stored XSS.
- **Finding 10 (React DOM XSS in InventoryView/HardwareDetailsView)**: The proposed safe DOM element construction using `document.createElement` and `.textContent` is robust.
- **Finding 11 (RandomGenerator Character Set Typo)**: Correcting the typo from `'G'` to `'J'` in `AllowableCharacters` is verified as completely sound.

---

## 5. Required Actions & Recommendations

To achieve production readiness and approval, `REMEDIATION_IMPLEMENTATION_PLAN.md` must be updated with the following revisions:

1. **Refactor `ValidateDeviceAccessFilter`**:
   - Store authenticated API key metadata in `HttpContext.Items["ValidatedApiToken"]` inside `ApiAuthorizationFilter`.
   - In `ValidateDeviceAccessFilter`, read exclusively from `HttpContext.User` (session) or `HttpContext.Items["ValidatedApiToken"]` (API key). Never read `Request.Headers["OrganizationID"]`.
   - Update API key queries to support MSP parent-child organization relationships:
     `(d.OrganizationID == token.OrganizationID || db.Organizations.Any(o => o.ID == d.OrganizationID && o.ParentOrganizationId == token.OrganizationID))`.
   - Support Server Admin API keys with `FullAccess`.
2. **Harden Attended Remote Control PIN Mechanism**:
   - Introduce a failed attempt counter (`session.FailedPinAttempts`). Lock out / invalidate the session code after 5 failed attempts.
   - Introduce a 15-minute TTL for attended sessions in `RemoteControlSessionCache.RemoveExpiredSessions`.
   - Single-use consumption: rotate or transition the PIN once the primary viewer connects.
   - Populate `SessionInfo.OrganizationId` when attended support sessions are launched from enrolled devices.
3. **Fix Code & Test Syntax/Semantic Errors**:
   - Replace `return Forbid("message")` with `return StatusCode(StatusCodes.Status403Forbidden, "message")` or `return Forbid()`.
   - Replace `as UnauthorizedResult` with `as UnauthorizedObjectResult` in `SelfServiceAppsControllerTests`.
   - Replace `_dataService.GetOrganization(...)` with `await _dataService.GetOrganizationById(parsedOrgGuid.ToString())` and check `orgResult.IsSuccess`.
   - Update `LoginControllerTests` to qualify `LoginController.CompleteAdminPasswordSetupRequest`, reference `_testData.Org1Admin1`, and properly seed passwords.
   - Provide concrete test scaffolding for `AgentHubTests` and new test classes.
