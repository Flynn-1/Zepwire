# Comprehensive Empirical Verification Analysis: Findings 6 – 11

**Investigator**: Explorer 3 (`teamwork_explorer`)  
**Workspace**: `/Users/sam/Documents/zepwire`  
**Reference Document**: `SECURITY_AUDIT_REPORT.md` (Findings 6 through 11)  
**Investigation Date**: 2026-11-01  
**Integrity Mode**: Read-Only Source Code Inspection  

---

## Executive Summary Matrix

| Finding ID | Finding Title | Audit Severity | Verified Status | Primary Affected File(s) & Line Numbers | Key Technical Takeaway |
| :--- | :--- | :---: | :---: | :--- | :--- |
| **Finding 6** | Unconditional Production TLS Certificate Validation Bypass | High (CVSS 7.4) | **CONFIRMED** | `AgentHubConnection.cs#L187-L194`<br/>`DesktopHubConnection.cs#L609-L616`<br/>`Agent/Program.cs#L157`<br/>`ScriptExecutor.cs#L151,L345`<br/>`Desktop.UI/App.axaml.cs#L169` | Unconditional bypass active across 6 key network locations in production binaries; developer intentionally guarded line 1019 with `#if DEBUG` in `AgentHubConnection.cs`, demonstrating other locations are accidental omissions. |
| **Finding 7** | Arbitrary Command Injection in Dynamic Installers | Medium (CVSS 6.8) | **CONFIRMED (Refined)** | `ClientDownloadsController.cs#L129-L133, L295, L328, L413` | Anonymous endpoint `[HttpGet("{platformId}/{organizationId}")]` interpolates raw route string into PowerShell (`.ps1`), Bash (`.sh`), AND binary self-extracting archive (`.bin`) script headers without validation. |
| **Finding 8** | Attended Remote Session Hijacking via Non-Cryptographic PRNG | Medium (CVSS 5.9) | **CONFIRMED** | `DesktopHub.cs#L73-L90`<br/>`ViewerHub.cs#L508-L525` | Attended session IDs are 9 digits generated via `new Random()` and `random.Next(0, 999)` (999 never generated); attended mode completely skips `accessKey` verification in `ViewerHub`. |
| **Finding 9** | Stored XSS & Phishing Injection in Public Support Alerting | Medium (CVSS 5.4) | **CONFIRMED** | `PublicSupportController.cs#L9, L42-L54, L57, L78`<br/>`EmailSender.cs#L71-L74` | Unauthenticated anonymous route interpolates raw user inputs into HTML email sent directly to organization administrators and stored in database alert log without HTML encoding. |
| **Finding 10** | Client-Side DOM XSS in Remote Control Error & Loading Rendering | Low (CVSS 4.3) | **CONFIRMED (Refined)** | `InventoryView.tsx#L524-L527, L554-L563`<br/>`HardwareDetailsView.tsx#L641-L644, L664-L673` | Unsanitized error messages `${msg}` assigned to `newTab.document.body.innerHTML`; additionally, unescaped asset hostname/brand strings injected directly via `newTab.document.write()`. |
| **Finding 11** | Character Set Typo in RandomGenerator | Low (Quality / Entropy) | **CONFIRMED** | `Shared/Helpers/RandomGenerator.cs#L7` | Constant string contains duplicate 'G' and missing 'J' (`...GHIGKLM...`), skewing entropy and eliminating 'J' from all API keys, OTPs, expiring tokens, and remote control access keys. |

---

## Detailed Empirical Findings & Verification Traces

---

### Finding 6: Unconditional Production TLS Certificate Validation Bypass

#### 1. Vulnerability Overview
* **Reported Severity**: High (CVSS 7.4)
* **CWE**: CWE-295 (Improper Certificate Validation)
* **Verification Status**: **CONFIRMED**

#### 2. Empirical Code Evidence
Direct inspection across the endpoint Agent, Desktop client, and shared streaming libraries reveals widespread, unconditional disabling of server TLS certificate validation.

##### Point 6.1: `Agent/Services/AgentHubConnection.cs#L183-L195`
```csharp
180:                 _hubConnection = new HubConnectionBuilder()
181:                     .WithUrl(hubUrl, options =>
182:                     {
183:                         options.Headers.Add("ngrok-skip-browser-warning", "true");
184:                         options.HttpMessageHandlerFactory = handler =>
185:                         {
186:                             if (handler is HttpClientHandler clientHandler)
187:                             {
188:                                 clientHandler.ServerCertificateCustomValidationCallback = HttpClientHandler.DangerousAcceptAnyServerCertificateValidator;
189:                             }
190:                             return handler;
191:                         };
192:                         options.WebSocketConfiguration = sockets =>
193:                         {
194:                             sockets.RemoteCertificateValidationCallback = (sender, cert, chain, errors) => true;
195:                         };
196:                     })
```
* **Observation**: Both the HTTP negotiation phase (`HttpMessageHandlerFactory`) and the WebSocket transport phase (`WebSocketConfiguration`) unconditionally accept any TLS certificate. There is no `#if DEBUG` preprocessor directive, no configuration check, and no validation against trusted Certificate Authorities.

##### Point 6.2: `Desktop.Shared/Services/DesktopHubConnection.cs#L605-L617`
```csharp
605:                     options.HttpMessageHandlerFactory = handler =>
606:                     {
607:                         if (handler is HttpClientHandler clientHandler)
608:                         {
609:                             clientHandler.ServerCertificateCustomValidationCallback = HttpClientHandler.DangerousAcceptAnyServerCertificateValidator;
610:                         }
611:                         return handler;
612:                     };
613:                     options.WebSocketConfiguration = sockets =>
614:                     {
615:                         sockets.RemoteCertificateValidationCallback = (sender, cert, chain, errors) => true;
616:                     };
```
* **Observation**: The desktop screen streaming component unconditionally bypasses certificate validation for both HTTP handshake and WebSockets.

##### Point 6.3: `Agent/Program.cs#L151-L158`
```csharp
151:         services.AddHttpClient(string.Empty, client =>
152:         {
153:             client.DefaultRequestHeaders.Add("ngrok-skip-browser-warning", "true");
154:         })
155:         .ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler
156:         {
157:             ServerCertificateCustomValidationCallback = HttpClientHandler.DangerousAcceptAnyServerCertificateValidator
158:         });
```
* **Observation**: In the dependency injection registration for the Agent service, the default `IHttpClientFactory` configuration disables certificate validation unconditionally across the entire application runtime.

##### Point 6.4: `Agent/Services/ScriptExecutor.cs#L149-L153` & `L343-L347`
```csharp
// RunSavedScript (L149-L153):
149:             using var handler = new HttpClientHandler
150:             {
151:                 ServerCertificateCustomValidationCallback = HttpClientHandler.DangerousAcceptAnyServerCertificateValidator
152:             };
153:             using var hc = new HttpClient(handler);

// SendResultsToApi (L343-L347):
343:             using var handler = new HttpClientHandler
344:             {
345:                 ServerCertificateCustomValidationCallback = HttpClientHandler.DangerousAcceptAnyServerCertificateValidator
346:             };
347:             using var httpClient = new HttpClient(handler);
```
* **Observation**: Script downloads (`/api/SavedScripts/{savedScriptId}`) and script execution telemetry reporting (`/api/ScriptResults`) both create standalone `HttpClientHandler` instances with explicit unconditional certificate validation bypass.

##### Point 6.5: `Desktop.UI/App.axaml.cs#L167-L171`
```csharp
167:             using var handler = new HttpClientHandler
168:             {
169:                 ServerCertificateCustomValidationCallback = HttpClientHandler.DangerousAcceptAnyServerCertificateValidator
170:             };
171:             using var client = new HttpClient(handler);
172:             var response = await client.GetAsync($"{config.Host}/api/Branding");
```
* **Observation**: Fetching branding customization parameters disables TLS validation unconditionally.

##### Critical Empirical Contrast: `Agent/Services/AgentHubConnection.cs#L1017-L1020`
```csharp
1014:                 var handler = new HttpClientHandler
1015:                 {
1016:                     AllowAutoRedirect = true,
1017: #if DEBUG
1018:                     // Debug-only: allow self-signed certificates against local development servers.
1019:                     ServerCertificateCustomValidationCallback = HttpClientHandler.DangerousAcceptAnyServerCertificateValidator
1020: #endif
1021:                 };
```
* **Analysis**: Line 1017 explicitly documents: `// Debug-only: allow self-signed certificates against local development servers.` and encloses the bypass in `#if DEBUG`. This demonstrates conclusively that developer intent was to restrict certificate bypass to debug builds, but the bypass was left unshielded in the other 6 critical locations.

#### 3. Exploitability & Threat Mechanics
An active adversary positioned in the network path (e.g. ARP cache poisoning on local LAN, rogue Wi-Fi access point, compromised DNS resolver, or BGP hijack) can present any self-signed or invalid TLS certificate. Because the Agent and Desktop client unconditionally trust any certificate:
1. The adversary terminates the TLS tunnel and inspects plaintext traffic, extracting `ServerVerificationToken`, `DeviceID`, and session tokens.
2. The adversary can inject arbitrary SignalR commands into the `AgentHub` channel, causing the Agent (running as `NT AUTHORITY\SYSTEM` on Windows or `root` on Linux/macOS) to execute arbitrary shell scripts.
3. The adversary can intercept `ScriptExecutor` calls to `/api/SavedScripts/{savedScriptId}` and replace the script payload with malicious binaries.

#### 4. Remediation Implementation Outline
1. In `Agent/Services/AgentHubConnection.cs`, remove `clientHandler.ServerCertificateCustomValidationCallback` and `sockets.RemoteCertificateValidationCallback` in Release builds (or enclose strictly in `#if DEBUG`).
2. In `Desktop.Shared/Services/DesktopHubConnection.cs`, remove the bypass handlers.
3. In `Agent/Program.cs`, configure standard TLS certificate chain validation.
4. In `Agent/Services/ScriptExecutor.cs` and `Desktop.UI/App.axaml.cs`, use the standard injected `IHttpClientFactory` without disabling certificate validation.
5. If self-signed certificates must be supported in enterprise deployments, implement a configurable certificate thumbprint pinning or custom root CA trust store feature in `appsettings.json`.

---

### Finding 7: Arbitrary Command Injection in Dynamic Installers

#### 1. Vulnerability Overview
* **Reported Severity**: Medium (CVSS 6.8)
* **CWE**: CWE-78 (OS Command Injection)
* **Verification Status**: **CONFIRMED (Refined with additional vector)**

#### 2. Empirical Code Evidence

##### Point 7.1: Unauthenticated Route Definition (`Server/API/ClientDownloadsController.cs#L129-L133`)
```csharp
129:     [HttpGet("{platformId}/{organizationId}")]
130:     public async Task<IActionResult> GetInstaller(string platformId, string organizationId)
131:     {
132:         return await GetInstallFile(organizationId, platformId);
133:     }
```
* **Observation**: Contrast with line 117 (`[ServiceFilter(typeof(ApiAuthorizationFilter))]` and `[RequiresPermission("downloads")]`). The two-segment route `GET /api/ClientDownloads/{platformId}/{organizationId}` is **completely anonymous and unauthenticated**.
* The `organizationId` parameter is accepted as a raw string directly from the URL path. No `Guid.TryParse`, regex, or database lookup is performed on `organizationId`.

##### Point 7.2: PowerShell Script Generation (`Server/API/ClientDownloadsController.cs#L411-L414`)
```csharp
404:                         var orgIndex = fileContents.IndexWhere(x => 
405:                             x.Contains("[string]$Organization = $null", StringComparison.OrdinalIgnoreCase));
...
412:                         fileContents[hostIndex] = $"[string]$HostName = \"{serverUrl}\"";
413:                         fileContents[orgIndex] = $"[string]$Organization = \"{organizationId}\"";
414:                         var fileBytes = Encoding.UTF8.GetBytes(string.Join("\n", fileContents));
415: 
416:                         return File(fileBytes, "application/octet-stream", "Install-Zepwire.ps1");
```
* **Observation**: Direct string interpolation into PowerShell code. If `organizationId` contains double quotes and command delimiters, arbitrary PowerShell statements are embedded.

##### Point 7.3: Bash Script Generation (`Server/API/ClientDownloadsController.cs#L290-L298`)
```csharp
289:         var hostIndex = fileContents.IndexOf("HostName=");
290:         var orgIndex = fileContents.IndexOf("Organization=");
291: 
292:         var serverUrl = await GetServerUrl();
293: 
294:         if (hostIndex >= 0) fileContents[hostIndex] = $"HostName=\"{serverUrl}\"";
295:         if (orgIndex >= 0) fileContents[orgIndex] = $"Organization=\"{organizationId}\"";
296:         var fileBytes = Encoding.UTF8.GetBytes(string.Join("\n", fileContents));
297:         return File(fileBytes, "application/octet-stream", fileName);
```
* **Observation**: Direct string interpolation into Bash shell script lines.

##### Point 7.4: Binary Self-Extractor Archive Header Generation (`Server/API/ClientDownloadsController.cs#L326-L329`) — *Discovered Extension*
```csharp
326:         // Replace HostName and Organization in header
327:         headerText = headerText.Replace("HostName=\"\"", $"HostName=\"{serverUrl}\"");
328:         headerText = headerText.Replace("Organization=\"\"", $"Organization=\"{organizationId}\"");
329: 
330:         var modifiedHeaderBytes = Encoding.UTF8.GetBytes(headerText + "::tar::$\n");
```
* **Observation**: For `Zepwire_LinuxAgent_x64.bin`, `GetBinInstaller` also performs raw text replacement in the bash decompression stub header before the tar marker.

#### 3. Exploitability & Threat Mechanics
An unauthenticated remote attacker can construct a crafted installer URL.
* For PowerShell:  
  Request: `GET /api/ClientDownloads/WindowsInstaller/test"; Start-Process calc.exe; #`  
  Generated line in `Install-Zepwire.ps1`:
  ```powershell
  [string]$Organization = "test"; Start-Process calc.exe; #"
  ```
* For Bash / Linux:  
  Request: `GET /api/ClientDownloads/UbuntuInstaller-x64/test%22%3B%20id%3B%20%23`  
  Generated line in `Install-Ubuntu-x64.sh`:
  ```bash
  Organization="test"; id; #"
  ```
When a system administrator or automated deployment script downloads and executes this installer script under `sudo` or Administrator privileges, the injected command executes with root / SYSTEM privileges.

#### 4. Remediation Implementation Outline
1. Validate `organizationId` format strictly at entry:
   ```csharp
   if (!string.IsNullOrWhiteSpace(organizationId) && !Guid.TryParse(organizationId, out _))
   {
       return BadRequest("Invalid organization ID format.");
   }
   ```
2. Verify that the requested `organizationId` corresponds to an existing organization in `_dataService`.
3. Require authentication or an installation token for installer downloads.

---

### Finding 8: Attended Remote Control Session Hijacking via Non-Cryptographic PRNG

#### 1. Vulnerability Overview
* **Reported Severity**: Medium (CVSS 5.9)
* **CWE**: CWE-330 (Use of Insufficiently Random Values), CWE-306 (Missing Authentication)
* **Verification Status**: **CONFIRMED**

#### 2. Empirical Code Evidence

##### Point 8.1: PRNG and Session ID Generation (`Server/Hubs/DesktopHub.cs#L73-L90`)
```csharp
73:         var random = new Random();
74:         var sessionId = string.Empty;
75: 
76:         while (true)
77:         {
78:             sessionId = "";
79:             for (var i = 0; i < 3; i++)
80:             {
81:                 sessionId += random.Next(0, 999).ToString().PadLeft(3, '0');
82:             }
83: 
84:             SessionInfo.AttendedSessionId = sessionId;
85:             if (_sessionCache.TryAdd(sessionId, SessionInfo))
86:             {
87:                 break;
88:             }
89:             await Task.Yield();
90:         }
```
* **Observation**:
  1. `new Random()` instantiates standard non-cryptographic `System.Random`. In .NET, its internal state is small and predictable from observations of output sequences.
  2. `random.Next(0, 999)` specifies an upper bound of `999`. In .NET, `Random.Next(minValue, maxValue)` is **exclusive of `maxValue`**. The maximum return value is `998`.
  3. Consequently, the digits `999` are **never produced** for any 3-digit triplet. The total possible combinations are $(999)^3 = 997,002,999$ instead of $1,000,000,000$, introducing statistical bias.

##### Point 8.2: Bypassed Access Key Check for Attended Mode (`Server/Hubs/ViewerHub.cs#L508-L525`)
```csharp
508:         if (session.Mode == RemoteControlMode.Unattended &&
509:             accessKey != session.AccessKey)
510:         {
511:             _logger.LogError("Access key does not match for unattended session...");
518:             return Result.Fail("Authorization failed.");
519:         }
520: 
521:         if (session.RequireAuthentication && Context.User?.Identity?.IsAuthenticated != true)
522:         {
523:             _logger.LogWarning("Remote session {sessionId} requires authentication, but user is unauthenticated.", sessionId);
524:             return Result.Fail("Authentication is required to view this session.");
525:         }
```
* **Observation**:
  1. Lines 508-509 explicitly verify `accessKey` **only** if `session.Mode == RemoteControlMode.Unattended`. For `RemoteControlMode.Attended`, **no access key is checked**.
  2. In `ViewerHub.cs#L580-L588`, if the session is attended, the server immediately dispatches `RequestScreenCast` to the streamer:
     ```csharp
     SessionInfo.Mode = RemoteControlMode.Attended;
     await _desktopHub.Clients.Client(SessionInfo.DesktopConnectionId).RequestScreenCast(...);
     ```
  3. Any authenticated user on the server (from any organization or tenant) can supply any 9-digit `sessionId`. There is no check verifying that the user belongs to the same organization as the attended session!
  4. If `session.RequireAuthentication` is configured to `false` (e.g. for quick ad-hoc support sessions), any unauthenticated user on the internet can connect.

#### 3. Exploitability & Threat Mechanics
Because the 9-digit session code is the sole secret required to join an attended session, and because `System.Random` is non-cryptographic:
1. An attacker can predict future session IDs based on observed past IDs or brute-force the 9-digit keyspace.
2. An attacker connects to `ViewerHub.SendScreenCastRequestToDevice(predictedId, "", "SupportTech")`.
3. The end-user desktop displays a prompt: "SupportTech would like to view your screen." If the user clicks accept (or if unattended elevation occurred), the attacker gains full screen observation and remote mouse/keyboard control.

#### 4. Remediation Implementation Outline
1. Replace `new Random()` with cryptographic PRNG:
   ```csharp
   var num = RandomNumberGenerator.GetInt32(100_000_000, 1_000_000_000);
   sessionId = num.ToString();
   ```
2. Generate an ephemeral access secret or PIN that the technician must provide alongside the session ID.
3. Validate tenant boundaries and permissions for the connecting viewer.

---

### Finding 9: Stored XSS & Phishing Injection in Public Support Alerting

#### 1. Vulnerability Overview
* **Reported Severity**: Medium (CVSS 5.4)
* **CWE**: CWE-79 (Improper Neutralization of Input During Web Page Generation)
* **Verification Status**: **CONFIRMED**

#### 2. Empirical Code Evidence

##### Point 9.1: Anonymous Route & Raw String Concatenation (`Server/API/PublicSupportController.cs#L9-L54`)
```csharp
9:  [AllowAnonymous]
10: public class PublicSupportController : ControllerBase
...
27:     public async Task<IActionResult> SubmitSupportRequest(string deviceId, [FromBody] SupportRequestDto request)
...
42:         var alertParts = new List<string>
43:         {
44:             "<strong>Support Request</strong>",
45:             $"<strong>Name:</strong> {request.Name}",
46:             $"<strong>Email:</strong> {request.Email}",
47:             $"<strong>Phone:</strong> {request.Phone ?? "N/A"}",
48:             $"<strong>Chat Response OK:</strong> {(request.ChatResponseOk ? "Yes" : "No")}",
49:             $"<strong>Message:</strong><br/>{request.Message}"
50:         };
51: 
52:         var alertMessage = string.Join("  ", alertParts);
53:         var emailMessage = string.Join("<br />", alertParts);
```
* **Observation**: Unauthenticated callers supply `request.Name`, `request.Email`, `request.Phone`, and `request.Message`. None of these fields undergo HTML encoding (`WebUtility.HtmlEncode`) or HTML sanitization.

##### Point 9.2: Database Storage & Email Dispatch (`Server/API/PublicSupportController.cs#L57, L78`)
```csharp
57:             await _dataService.AddAlert(deviceId, orgId, alertMessage);
...
78:                 await _emailSender.SendEmailAsync(email!, "Support Request", emailMessage, orgId);
```
* In `Server/Services/AlertService.cs#L59-L67`: `alertMessage` is stored raw into the `Alerts` table in the database and dispatched via webhook (`alert.created`).
* In `Server/Services/EmailSender.cs#L71-L74`:
  ```csharp
  message.Body = new TextPart(TextFormat.Html)
  {
      Text = htmlMessage
  };
  ```
  The email body is formatted explicitly as HTML.

#### 3. Exploitability & Threat Mechanics
An unauthenticated external attacker sends a POST request to `/api/PublicSupport/{deviceId}` with a payload in `request.Message` or `request.Name`:
```json
{
  "name": "<a href=\"https://evil-phish.com\">Urgent IT Security Update</a>",
  "email": "attacker@evil.com",
  "message": "<img src=\"https://evil.com/track.png\" /><script>alert(1)</script>"
}
```
1. **Phishing Injection**: Organization administrators receive an official email generated from the Zepwire server containing attacker-controlled HTML links and spoofed text that appears as legitimate system alerts.
2. **Stored XSS**: When alert logs are rendered in consoles that do not sanitize alert text, the injected HTML and scripts execute within the administrative context.

#### 4. Remediation Implementation Outline
1. HTML-encode all incoming fields in `PublicSupportController.cs`:
   ```csharp
   var safeName = WebUtility.HtmlEncode(request.Name);
   var safeEmail = WebUtility.HtmlEncode(request.Email);
   var safePhone = WebUtility.HtmlEncode(request.Phone ?? "N/A");
   var safeMessage = WebUtility.HtmlEncode(request.Message);
   ```
2. Implement rate limiting and anti-bot protection (CAPTCHA) on `/api/PublicSupport/{deviceId}`.

---

### Finding 10: Client-Side DOM XSS in Remote Control Error & Loading Rendering

#### 1. Vulnerability Overview
* **Reported Severity**: Low (CVSS 4.3)
* **CWE**: CWE-79 (Cross-site Scripting)
* **Verification Status**: **CONFIRMED (Refined with additional vector)**

#### 2. Empirical Code Evidence

##### Point 10.1: Error Message DOM Assignment (`Zepwire.Web/src/components/InventoryView.tsx#L551-L564`)
```typescript
551:     } catch (err: any) {
552:       const msg = err.message || 'Failed to start remote control. Device may be offline.';
553:       if (newTab && !newTab.closed) {
554:         newTab.document.body.innerHTML = `
555:           <div style="background:#0b0f19;color:#f8fafc;font-family:-apple-system,BlinkMacSystemFont,'Segoe UI',Roboto,sans-serif;display:flex;align-items:center;justify-content:center;height:100vh;margin:0;">
556:             <div style="text-align:center;max-width:440px;padding:36px;background:#131b2e;border:1px solid #ef444455;border-radius:14px;box-shadow:0 20px 40px rgba(0,0,0,0.6);">
557:               <div style="font-size:36px;margin-bottom:12px;">⚠️</div>
558:               <h2 style="margin:0 0 10px;font-size:18px;color:#f87171;font-weight:600;">Remote Control Failed</h2>
559:               <p style="margin:0 0 24px;color:#94a3b8;font-size:14px;line-height:1.5;">${msg}</p>
560:               <button onclick="window.close()" ...>Close Tab</button>
561:             </div>
562:           </div>
563:         `;
564:       }
```

##### Point 10.2: Error Message DOM Assignment (`Zepwire.Web/src/components/HardwareDetailsView.tsx#L661-L674`)
```typescript
661:                 } catch (e: any) {
662:                   const msg = e.message || "Could not start remote control.";
663:                   if (newTab && !newTab.closed) {
664:                     newTab.document.body.innerHTML = `
665:                       ...
669:                           <p style="margin:0 0 24px;color:#94a3b8;font-size:14px;line-height:1.5;">${msg}</p>
670:                           <button onclick="window.close()" ...>Close Tab</button>
671:                         </div>
672:                       </div>
673:                     `;
674:                   }
```

##### Point 10.3: Loading State `document.write` Unescaped Injection — *Discovered Extension*
In both files, the initial tab loading screen writes raw HTML via `newTab.document.write(...)`:
* `InventoryView.tsx#L523-L527`:
  ```typescript
  523:   <div class="status-message">
  524:     Connecting to ${asset.brandModel || asset.hostname || asset.id}...
  525:   </div>
  ```
* `HardwareDetailsView.tsx#L640-L644`:
  ```typescript
  640:   <div class="status-message">
  641:     Connecting to ${asset.brandModel || asset.hostname || asset.id}...
  642:   </div>
  ```
* **Observation**: If an enrolled device reports a crafted hostname or model containing HTML/JS characters (e.g. `Laptop <img src=x onerror=alert(document.domain)>`), opening remote control renders this string into `newTab.document.write` before any network call occurs.

#### 3. Exploitability & Threat Mechanics
`newTab` is created via `window.open('', '_blank')` within the same origin (`window.origin`). Setting `newTab.document.body.innerHTML` or `newTab.document.write` with unsanitized variables executes JavaScript in the origin context of the management console, allowing access to `localStorage`, session cookies, and API tokens.

#### 4. Remediation Implementation Outline
1. Replace `newTab.document.body.innerHTML` with safe DOM construction:
   ```typescript
   const errorParagraph = newTab.document.createElement('p');
   errorParagraph.textContent = msg;
   ```
2. Escape `asset.brandModel`, `asset.hostname`, and `asset.id` before calling `newTab.document.write()`, or set text content via `statusDiv.textContent`.

---

### Finding 11: Character Set Typo in RandomGenerator

#### 1. Vulnerability Overview
* **Reported Severity**: Low (Quality / Entropy Skew)
* **CWE**: CWE-331 (Insufficient Entropy)
* **Verification Status**: **CONFIRMED**

#### 2. Empirical Code Evidence
Direct inspection of `Shared/Helpers/RandomGenerator.cs#L7-L13`:
```csharp
5:  public class RandomGenerator
6:  {
7:      private const string AllowableCharacters = "abcdefghijklmnopqrstuvwxyzABCDEFGHIGKLMNOPQRSTUVWXYZ0123456789";
8:  
9:      public static string GenerateString(int length)
10:     {
11:         var bytes = RandomNumberGenerator.GetBytes(length);
12:         return new string(bytes.Select(x => AllowableCharacters[x % AllowableCharacters.Length]).ToArray());
13:     }
```

##### Character Array Verification:
```
Index 00-25: 'a' through 'z' (26 characters)
Index 26-31: 'A', 'B', 'C', 'D', 'E', 'F'
Index 32:    'G' (First occurrence)
Index 33-34: 'H', 'I'
Index 35:    'G' (DUPLICATE OCCURRENCE — TYPO FOR 'J')
Index 36-51: 'K' through 'Z' (16 characters)
Index 52-61: '0' through '9' (10 characters)
Total characters: 62
```
* Character `'J'` is completely missing ($0$ occurrences).
* Character `'G'` appears twice (index 32 and index 35).

##### Downstream Usages Across Codebase:
1. `Server/Services/ExpiringTokenService.cs#L31`: `RandomGenerator.GenerateString(36)` (secret tokens for agent script retrieval and API authentication).
2. `Server/Services/OtpProvider.cs#L29`: `RandomGenerator.GenerateString(16)` (one-time passwords for remote viewer authorization).
3. `Server/API/RemoteControlController.cs#L141`: `RandomGenerator.GenerateAccessKey()` (64-character session access keys).
4. `Server/API/ApiKeysController.cs#L48`: `RandomGenerator.GenerateString(48)` (API keys for external automation).
5. `Server/Hubs/CircuitConnection.cs#L267`: `RandomGenerator.GenerateAccessKey()`.
6. `Server/Models/RemoteControlSession.cs#L97`: `RandomGenerator.GenerateAccessKey()`.

#### 3. Exploitability & Threat Mechanics
* Probability of `'G'`: $2 / 62 \approx 3.226\%$ (twice the probability of any other character: $1 / 62 \approx 1.613\%$).
* Probability of `'J'`: $0\%$.
* In addition, using `x % 62` on uniform bytes `0..255` introduces a slight modulo bias for the first 8 characters (`a` through `h`), since $256 \pmod{62} = 8$ (five byte values map to indices 0..7 vs four for indices 8..61).
* **Impact**: While keys generated with length 36–64 retain sufficient entropy to resist brute-force attacks in practice, knowledge of this flaw allows an attacker to reduce the search space by eliminating all candidates containing uppercase `'J'`.

#### 4. Remediation Implementation Outline
Correct the constant in `Shared/Helpers/RandomGenerator.cs#L7`:
```csharp
private const string AllowableCharacters = "abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789";
```
Additionally, consider eliminating modulo bias by discarding bytes $\ge 248$ before applying modulo 62.

---

## Conclusion & Verification Summary

All 6 audited findings (Findings 6, 7, 8, 9, 10, and 11) have been **empirically confirmed** against the active Zepwire codebase. In addition, two findings were **refined** with new technical discoveries:
- Finding 7 has an additional command injection vector in `GetBinInstaller` (`.bin` binary self-extracting archive header replacement).
- Finding 10 has an additional DOM injection vector via `newTab.document.write` with unsanitized device hostnames and brand models in both `InventoryView.tsx` and `HardwareDetailsView.tsx`.
