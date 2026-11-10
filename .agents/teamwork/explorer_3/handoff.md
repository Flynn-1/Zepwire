# Handoff Report — Explorer 3 (Findings 6 – 11)

## 1. Observation

Direct source code inspection confirmed the following exact lines and behaviors across the Zepwire codebase:

- **Finding 6 (Unconditional TLS Bypass)**:
  - `Agent/Services/AgentHubConnection.cs#L187`: `clientHandler.ServerCertificateCustomValidationCallback = HttpClientHandler.DangerousAcceptAnyServerCertificateValidator;`
  - `Agent/Services/AgentHubConnection.cs#L193`: `sockets.RemoteCertificateValidationCallback = (sender, cert, chain, errors) => true;`
  - `Desktop.Shared/Services/DesktopHubConnection.cs#L609`: `clientHandler.ServerCertificateCustomValidationCallback = HttpClientHandler.DangerousAcceptAnyServerCertificateValidator;`
  - `Desktop.Shared/Services/DesktopHubConnection.cs#L615`: `sockets.RemoteCertificateValidationCallback = (sender, cert, chain, errors) => true;`
  - `Agent/Program.cs#L157`: `ServerCertificateCustomValidationCallback = HttpClientHandler.DangerousAcceptAnyServerCertificateValidator;` in default `IHttpClientFactory` registration.
  - `Agent/Services/ScriptExecutor.cs#L151` and `#L345`: Standalone `HttpClientHandler` instances bypassing TLS validation for script download and result submission.
  - `Desktop.UI/App.axaml.cs#L169`: Bypass in `FetchBrandingAsync`.
  - Contrast: `Agent/Services/AgentHubConnection.cs#L1017-L1020` has an explicit `#if DEBUG` block for self-signed development servers, demonstrating that unconditional bypasses in production lines were accidental oversights.

- **Finding 7 (Command Injection in Installers)**:
  - `Server/API/ClientDownloadsController.cs#L129-L133`: `[HttpGet("{platformId}/{organizationId}")]` is completely anonymous and unauthenticated.
  - `Server/API/ClientDownloadsController.cs#L413`: `fileContents[orgIndex] = $"[string]$Organization = \"{organizationId}\"";` (PowerShell generator).
  - `Server/API/ClientDownloadsController.cs#L295`: `if (orgIndex >= 0) fileContents[orgIndex] = $"Organization=\"{organizationId}\"";` (Bash generator).
  - `Server/API/ClientDownloadsController.cs#L328`: `headerText = headerText.Replace("Organization=\"\"", $"Organization=\"{organizationId}\"");` (Binary `.bin` stub generator).
  - `organizationId` is never validated or parsed as a GUID or restricted regex in any of these paths.

- **Finding 8 (Attended Remote Control PRNG & Hijacking)**:
  - `Server/Hubs/DesktopHub.cs#L73-L83`: `var random = new Random(); ... sessionId += random.Next(0, 999).ToString().PadLeft(3, '0');` in a loop of 3 iterations.
  - `random.Next(0, 999)` upper bound is exclusive, generating values in 0..998 (never 999).
  - `Server/Hubs/ViewerHub.cs#L508-L519`: `accessKey != session.AccessKey` check is enclosed in `if (session.Mode == RemoteControlMode.Unattended ...)`. For attended sessions, this check is completely bypassed.
  - `Server/Hubs/ViewerHub.cs#L521`: `session.RequireAuthentication` only checks if user is authenticated; it does not check device ownership or tenant boundary.

- **Finding 9 (Stored XSS / Phishing in Public Support)**:
  - `Server/API/PublicSupportController.cs#L9`: `[AllowAnonymous]` on controller.
  - `Server/API/PublicSupportController.cs#L42-L54`: Interpolates `request.Name`, `request.Email`, `request.Phone`, and `request.Message` directly into HTML strings (`alertMessage` and `emailMessage`) without `WebUtility.HtmlEncode`.
  - `Server/API/PublicSupportController.cs#L57`: Saves to database via `_dataService.AddAlert`.
  - `Server/API/PublicSupportController.cs#L78`: Dispatches email to organization admins via `_emailSender.SendEmailAsync`.
  - `Server/Services/EmailSender.cs#L71-L74`: Explicitly specifies `TextFormat.Html` for email message body.

- **Finding 10 (Client-Side DOM XSS)**:
  - `Zepwire.Web/src/components/InventoryView.tsx#L554-L563`: `newTab.document.body.innerHTML = ... <p ...>${msg}</p> ...`
  - `Zepwire.Web/src/components/HardwareDetailsView.tsx#L664-L673`: `newTab.document.body.innerHTML = ... <p ...>${msg}</p> ...`
  - `Zepwire.Web/src/components/InventoryView.tsx#L524-L527` & `HardwareDetailsView.tsx#L641-L644`: Initial loading screen writes `asset.brandModel || asset.hostname || asset.id` unescaped into `newTab.document.write(...)`.

- **Finding 11 (Typo in RandomGenerator)**:
  - `Shared/Helpers/RandomGenerator.cs#L7`: `"abcdefghijklmnopqrstuvwxyzABCDEFGHIGKLMNOPQRSTUVWXYZ0123456789"`
  - Uppercase 'J' is missing; uppercase 'G' appears twice (index 32 and index 35).
  - Skews entropy for all derived secrets across `ExpiringTokenService`, `OtpProvider`, `RemoteControlController`, and `ApiKeysController`.

---

## 2. Logic Chain

1. **Finding 6**:
   - Observation 6.1 shows `DangerousAcceptAnyServerCertificateValidator` and lambda `(s, c, ch, e) => true` attached to HTTP and WebSocket handlers in `AgentHubConnection.cs` and `DesktopHubConnection.cs`.
   - Inspection of compiler flags and source demonstrates no `#if DEBUG` guards exist around lines 187/193 or 609/615.
   - Therefore, release and production agent builds accept invalid/untrusted TLS certificates, enabling full network MitM interception and code injection.

2. **Finding 7**:
   - Observation 7.1 shows `[HttpGet("{platformId}/{organizationId}")]` is unauthenticated and accepts arbitrary string route inputs.
   - Observation 7.2-7.4 shows `organizationId` is interpolated verbatim between double quotes inside PowerShell, Bash, and binary bash stubs.
   - Therefore, supplying quotes and command delimiters allows an attacker to inject arbitrary commands into downloaded installer scripts.

3. **Finding 8**:
   - Observation 8.1 shows session IDs are generated with non-cryptographic `System.Random`.
   - Observation 8.2 shows attended sessions skip access key verification in `ViewerHub.cs`.
   - Therefore, any user (or unauthenticated actor if auth is disabled) guessing/predicting the 9-digit ID can connect to and hijack attended remote control sessions.

4. **Finding 9**:
   - Observation 9.1 shows unauthenticated public input is concatenated into HTML strings without HTML escaping.
   - Observation 9.2 shows this string is sent directly as an HTML email to administrators and saved to the database.
   - Therefore, attackers can send phishing links and stored XSS payloads under the guise of official system notifications.

5. **Finding 10**:
   - Observation 10.1 shows `err.message` is inserted into `document.body.innerHTML` without sanitization.
   - Observation 10.2 shows device hostnames are written directly to `document.write`.
   - Therefore, client-side DOM XSS is possible when opening remote control for devices with crafted names or upon receiving crafted error responses.

6. **Finding 11**:
   - Observation 11.1 directly reveals the string constant contains `"GHIGKLM"` instead of `"GHIJKLM"`.
   - Therefore, uppercase 'J' is never generated, and 'G' is twice as likely to be selected.

---

## 3. Caveats

1. **Dynamic Execution / Live Exploit Demonstration**: Under read-only instructions, no active exploit payloads or attack scripts were transmitted against live server instances. Verification is strictly static source code analysis and logic tracing.
2. **Web Browser DOM XSS Execution**: Modern browsers may treat certain `newTab.document.body.innerHTML` assignments with text-only error messages safely unless the server specifically reflects HTML in the HTTP error response; however, the unescaped `document.write` of device hostnames (discovered during this audit) constitutes an immediate XSS vulnerability regardless of server error response format.

---

## 4. Conclusion

All 6 target findings (Findings 6 through 11) are **CONFIRMED** with empirical evidence in the current codebase. Findings 7 and 10 have been **refined** to include additional vulnerable vectors (`GetBinInstaller` in Finding 7, and `document.write` hostname injection in Finding 10). Complete documentation with line references, exploit mechanics, and remediation outlines is recorded in `analysis.md`.

---

## 5. Verification Method

To independently reproduce and verify these findings:

1. **Verify Finding 6 (TLS Bypass)**:
   ```bash
   grep -n -C 3 "DangerousAcceptAnyServerCertificateValidator" Agent/Services/AgentHubConnection.cs Desktop.Shared/Services/DesktopHubConnection.cs Agent/Program.cs Agent/Services/ScriptExecutor.cs Desktop.UI/App.axaml.cs
   ```
   Check that only `Agent/Services/AgentHubConnection.cs:1017-1020` has `#if DEBUG`.

2. **Verify Finding 7 (Installer Command Injection)**:
   ```bash
   sed -n '129,134p; 290,298p; 325,332p; 410,416p' Server/API/ClientDownloadsController.cs
   ```
   Verify unauthenticated route and unescaped string interpolation into PowerShell and Bash files.

3. **Verify Finding 8 (Attended PRNG Session Hijacking)**:
   ```bash
   sed -n '73,93p' Server/Hubs/DesktopHub.cs
   sed -n '508,526p' Server/Hubs/ViewerHub.cs
   ```
   Verify `new Random()`, `random.Next(0, 999)`, and the `session.Mode == RemoteControlMode.Unattended` bypass of access key checks.

4. **Verify Finding 9 (Public Support HTML Injection)**:
   ```bash
   sed -n '42,54p; 76,80p' Server/API/PublicSupportController.cs
   sed -n '70,75p' Server/Services/EmailSender.cs
   ```
   Verify absence of `WebUtility.HtmlEncode` and use of `TextFormat.Html`.

5. **Verify Finding 10 (Client-side DOM XSS)**:
   ```bash
   grep -n -C 5 "document.body.innerHTML" Zepwire.Web/src/components/InventoryView.tsx Zepwire.Web/src/components/HardwareDetailsView.tsx
   grep -n -C 3 "document.write" Zepwire.Web/src/components/InventoryView.tsx Zepwire.Web/src/components/HardwareDetailsView.tsx
   ```

6. **Verify Finding 11 (RandomGenerator Typo)**:
   ```bash
   sed -n '7p' Shared/Helpers/RandomGenerator.cs
   ```
   Inspect `"ABCDEFGHIGKLMNOPQRSTUVWXYZ"` and check character at index 35.
