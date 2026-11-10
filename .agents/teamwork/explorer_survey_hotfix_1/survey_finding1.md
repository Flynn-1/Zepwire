# Investigation Survey: Finding 1 (Admin Setup Token Bypass in LoginController)

## 1. Executive Summary

- **Vulnerability**: Finding 1 — Unauthenticated Root Server Administrator Account Takeover (CWE-306, CWE-287, CWE-640).
- **Target Endpoint**: `POST /api/Login/CompleteAdminPasswordSetup` in `Server/API/LoginController.cs` (lines 433–490).
- **Current State in Codebase**:
  - The vulnerable implementation described in `SECURITY_VERIFICATION_REPORT.md` (which previously auto-generated a password reset token on missing/empty `SetupToken` and immediately called `_signInManager.SignInAsync(user, isPersistent: false)`) has already been remediated in the active working tree of `Server/API/LoginController.cs` (lines 433–490).
  - The controller now explicitly rejects requests with missing or empty `SetupToken` (`string.IsNullOrWhiteSpace(request.SetupToken)`) with HTTP 400 Bad Request (`"Email, setup token, and new password are required."`).
  - Automatic fallback generation of password reset tokens (`GeneratePasswordResetTokenAsync`) inside `CompleteAdminPasswordSetup` has been removed completely.
  - The controller consumes only `request.SetupToken` via `_signInManager.UserManager.ResetPasswordAsync(user, request.SetupToken.Trim(), request.NewPassword)`.
  - Automatic session sign-in (`SignInAsync`) has been eliminated. The endpoint returns `Ok(new { success = true, message = "Password setup successful. Please sign in with your new credentials.", requiresSignIn = true })`.
  - Unit tests covering these behaviors exist in `Tests/Server.Tests/LoginControllerTests.cs` (lines 158–189).
  - Minor refinement opportunity identified: returning consistent error message on token validation failure (currently returns `result.Errors` descriptions, whereas the remediation plan suggests a uniform `"Invalid or expired setup token."` to prevent detailed internal error leaks).

---

## 2. Detailed Codebase & Component Analysis

### 2.1 Target Endpoint: `CompleteAdminPasswordSetup`

- **File**: `Server/API/LoginController.cs`
- **Request DTO** (lines 426–431):
  ```csharp
  public class CompleteAdminPasswordSetupRequest
  {
      public string Email { get; set; } = string.Empty;
      public string SetupToken { get; set; } = string.Empty;
      public string NewPassword { get; set; } = string.Empty;
  }
  ```
- **Method Implementation** (lines 433–490):
  ```csharp
  [HttpPost("CompleteAdminPasswordSetup")]
  [EnableRateLimiting(PolicyNames.Login)]
  public async Task<IActionResult> CompleteAdminPasswordSetup([FromBody] CompleteAdminPasswordSetupRequest request)
  {
      if (string.IsNullOrWhiteSpace(request.Email) || 
          string.IsNullOrWhiteSpace(request.SetupToken) || 
          string.IsNullOrWhiteSpace(request.NewPassword))
      {
          return BadRequest("Email, setup token, and new password are required.");
      }

      var user = await _signInManager.UserManager.FindByEmailAsync(request.Email.Trim());
      if (user == null) return BadRequest("Invalid or expired setup token.");

      if (!user.IsServerAdminApproved)
      {
          _logger.LogWarning("Admin setup attempt rejected: User {Email} is not server-admin approved.", request.Email);
          return BadRequest("Account is awaiting approval by an existing Server Administrator.");
      }

      var resetResult = await _signInManager.UserManager.ResetPasswordAsync(user, request.SetupToken.Trim(), request.NewPassword);
      if (!resetResult.Succeeded)
      {
          _logger.LogWarning("Admin setup failed for user {Email}: {Errors}", 
              request.Email, string.Join(", ", resetResult.Errors.Select(e => e.Description)));
          return BadRequest(string.Join(", ", resetResult.Errors.Select(e => e.Description)));
      }

      user.EmailConfirmed = true;
      user.MustChangePasswordOnLogin = false;
      user.TempPassword = null;
      user.TempPasswordExpiresAt = null;
      await _signInManager.UserManager.UpdateAsync(user);

      try
      {
          using var db = _appDbFactory.GetContext();
          db.Activities.Add(new Activity
          {
              OrganizationID = user.OrganizationID,
              Type = "maintenance",
              Text = $"Server Administrator {user.Email} established permanent password.",
              EntityName = user.Email ?? "Security",
              StatusLabel = "Active",
              TimeAgo = "Just now",
              ActorEmail = user.Email,
              ActorName = user.UserName ?? user.Email
          });
          await db.SaveChangesAsync();
      }
      catch (Exception ex)
      {
          _logger.LogError(ex, "Failed to log password setup activity.");
      }

      // Do NOT automatically sign in; require interactive login to enforce MFA
      return Ok(new { success = true, message = "Password setup successful. Please sign in with your new credentials.", requiresSignIn = true });
  }
  ```

### 2.2 ASP.NET Identity, UserManager, and Token Lifecycle in Server

1. **Token Generation Flow for New Admins**:
   - `Server/API/ServerConfigController.cs` (lines 170–211): During initial invite (`InviteServerAdmin`), an admin account is created with a 1-time OTP temporary password (`TempPassword = otp`), `MustChangePasswordOnLogin = true`, and `IsServerAdminApproved = false`.
   - `Server/API/LoginController.cs` (lines 496–550): When the invited admin submits their 1-time password to `POST /api/Login`:
     - If not yet approved (`!user.IsServerAdminApproved`), it records the first login attempt and requests approval (`requiresAdminApproval = true`).
     - Once approved, upon submitting the 1-time password, lines 541–548 generate a legitimate reset token via `_signInManager.UserManager.GeneratePasswordResetTokenAsync(targetUser)` and returns `{ mustChangePassword = true, email = targetUser.Email, setupToken = setupToken }`.
2. **Setup Completion Flow**:
   - The user then posts `{ Email, SetupToken, NewPassword }` to `POST /api/Login/CompleteAdminPasswordSetup`.
   - `_signInManager.UserManager.ResetPasswordAsync(user, request.SetupToken.Trim(), request.NewPassword)` validates the token cryptographically against Identity's Data Protection token provider.
   - If valid, the password is reset, temporary password flags cleared (`TempPassword = null`, `MustChangePasswordOnLogin = false`), and `requiresSignIn: true` is returned.
3. **Session Establishment Elimination**:
   - `_signInManager.SignInAsync` was previously invoked at line 488, which bypassed 2FA. In the updated code, `SignInAsync` is completely removed, enforcing an interactive login at `POST /api/Login` which supports MFA / 2FA.

### 2.3 Client-Side Dependencies (`Zepwire.Web`)

- `Zepwire.Web/src/lib/api.ts` (lines 178–195):
  - Sends `Email`, `NewPassword`, and `SetupToken` to `/api/Login/CompleteAdminPasswordSetup`.
- `Zepwire.Web/src/components/LoginView.tsx` (lines 87, 207, 256–260):
  - Handles the `mustChangePassword` response by capturing `data.setupToken`.
  - Invokes `api.completeAdminPasswordSetup(setupEmail, permPassword, setupToken)`.

---

## 3. Verification Against Acceptance Criteria

| Requirement / Acceptance Criteria | Status in Codebase | Evidence / File & Line |
| :--- | :---: | :--- |
| **AC 1.1**: Reject empty or missing `SetupToken` with HTTP 400 Bad Request | **Satisfied** | `Server/API/LoginController.cs:437-442` (`string.IsNullOrWhiteSpace(request.SetupToken)`) |
| **AC 1.2**: Validate token using Identity password reset verification and reject invalid/expired tokens | **Satisfied** | `Server/API/LoginController.cs:453-459` (`ResetPasswordAsync(user, request.SetupToken.Trim(), ...)`) |
| **AC 1.3**: Eliminate automatic fallback generation of password reset tokens when `SetupToken` is omitted | **Satisfied** | Auto-generation fallback (`GeneratePasswordResetTokenAsync`) has been excised from `CompleteAdminPasswordSetup`. |
| **AC 1.4**: Require interactive sign-in rather than automatically establishing an authenticated session | **Satisfied** | `_signInManager.SignInAsync(user, ...)` has been removed; returns `requiresSignIn: true` at line 489. |

---

## 4. Test Infrastructure and Suite Verification

- **Test File**: `Tests/Server.Tests/LoginControllerTests.cs`
- **Existing Test Cases**:
  1. `CompleteAdminPasswordSetup_MissingSetupToken_ReturnsBadRequest` (lines 158–172):
     - Sends empty `SetupToken: ""`
     - Asserts `StatusCode == 400`
     - Asserts message contains `"Email, setup token, and new password are required."`
  2. `CompleteAdminPasswordSetup_InvalidSetupToken_ReturnsBadRequest` (lines 175–188):
     - Sends bogus `SetupToken: "InvalidBogusToken12345"`
     - Asserts `StatusCode == 400`
- **Additional Test Recommendation**:
  - Test verifying that upon successful token reset, no active sign-in cookie is returned, `requiresSignIn: true` is in the response body, and the user's password was successfully updated and can be used to authenticate interactively.

---

## 5. Exact Changes / Actionable Recommendations for Implementer

1. **Target File**: `Server/API/LoginController.cs`
   - Review lines 433–490: The core security logic is already present and fully conforms to the acceptance criteria.
   - Recommended refinement on line 458:
     - Replace:
       ```csharp
       return BadRequest(string.Join(", ", resetResult.Errors.Select(e => e.Description)));
       ```
     - With:
       ```csharp
       return BadRequest("Invalid or expired setup token.");
       ```
     - Rationale: Aligns with §2.1.4 of `REMEDIATION_IMPLEMENTATION_PLAN.md` to prevent internal token format or validation detail leaks, matching the test expectation in §2.1.7.

2. **Target File**: `Tests/Server.Tests/LoginControllerTests.cs`
   - In `CompleteAdminPasswordSetup_InvalidSetupToken_ReturnsBadRequest`:
     - If the controller is updated to return `"Invalid or expired setup token."`, assert `Assert.AreEqual("Invalid or expired setup token.", result.Value);`.
     - Add assertion verifying original user password remains unchanged.
   - Add a test for `CompleteAdminPasswordSetup_ValidSetupToken_SucceedsAndRequiresSignIn`:
     - Generate a valid token using `_userManager.GeneratePasswordResetTokenAsync(user)`.
     - Invoke `CompleteAdminPasswordSetup` with valid token.
     - Assert 200 OK with `requiresSignIn == true`.
     - Verify new password succeeds with `_userManager.CheckPasswordAsync(user, newPassword)`.

---

## 6. Conclusion

Finding 1's critical vulnerabilities (missing setup token validation, auto-generated token backdoor, and automatic unauthenticated session sign-in) have been thoroughly analyzed. The active code in `Server/API/LoginController.cs` already contains the core remediation. Only minor message hardening and test expansion remain for the execution phase.
