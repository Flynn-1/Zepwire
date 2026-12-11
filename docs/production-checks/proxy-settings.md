# Production check B — KnownProxies / ServerUrl / forwarded headers

Read-only verification performed 2026-12-11 on branch `main` (.NET 10).
No code was modified for this check.

## Verified code facts

### Settings defaults — `Server/Models/SettingsModel.cs`

| Setting | Default | Line |
|---|---|---|
| `KnownProxies` | `[]` (empty list) | 23 |
| `ServerUrl` | `""` (empty string) | 32 |

Both are **database-backed settings** (Settings page), not appsettings keys.
`Program.cs` loads them once at startup via `appDb.GetAppSettings()`
(line 236) — changes require a restart to take effect for forwarded-headers
wiring (see caveat below).

### ForwardedHeaders wiring — `Server/Program.cs`

- Lines 414–443: `ForwardedHeaders = XForwardedFor | XForwardedProto`,
  `ForwardLimit = 2`.
- `DockerGatewayIp` (from `ApplicationOptions`, `Server/Options/ApplicationOptions.cs`
  line 7) is parsed and added to `KnownProxies` when set (lines 426–429).
- Every parseable IP in `settings.KnownProxies` is added (lines 431–441);
  unparseable entries are silently skipped.
- No `KnownNetworks` ranges are configured (deliberate — see comment lines
  419–425).
- Lines 785–806: `app.UseForwardedHeaders()` runs unconditionally; when
  **both** `KnownProxies` is empty **and** `DockerGatewayIp` is unset, a
  startup **warning** is logged (startup does not fail). In that state the
  middleware trusts only loopback proxies by default, so `X-Forwarded-For`
  from a real reverse proxy is ignored.

### LocalOnlyFilter — `Server/Auth/LocalOnlyFilter.cs`

Checks `HttpContext.Connection.RemoteIpAddress` with `IPAddress.IsLoopback`
(lines 11–16); non-loopback → `401 Unauthorized`. Sole consumer:
`Server/API/HealthCheckController.cs` line 14 (`GET /api/HealthCheck`,
Docker healthcheck exercising the DB connection). Note the separate
`GET /health` endpoint (`Program.cs` line 1044, `MapHealthChecks`) is **not**
behind this filter.

Caveat (also documented in `Program.cs` lines 796–800): behind a loopback
reverse proxy (e.g. nginx on the same host), `RemoteIpAddress` is loopback
for **every** proxied request, so `LocalOnlyFilter` would admit remote
clients via that proxy. Restrict those endpoints at the proxy, or expose
them only on loopback.

### Email URL building — ServerUrl vs Request.Host

| Flow | Location | Behaviour |
|---|---|---|
| Org invite email | `Server/API/OrganizationManagementController.cs` lines 943–948 (`SendInvite`) | **Prefers `settings.ServerUrl`** (`TrimEnd('/')`), falls back to `{Request.Scheme}://{Request.Host}`. Invite link and logo URL both use this base. ✅ |
| Email confirmation | `Server/API/LoginController.cs` line 273 (`SendEmailConfirmationAsync`) | **Always** `{Request.Scheme}://{Request.Host}/confirm-email?...` — `ServerUrl` is **not** consulted. ⚠️ Gap, see below. |
| Password reset link | `OrganizationManagementController.cs` lines 840–845 | `Url.Page(..., protocol: Request.Scheme)` — host from request; returned in the API response body, not emailed. |

Other `ServerUrl` consumers (for context): `ClientDownloadsController`
(installer URLs, with an F-02 HTTPS upgrade for non-loopback `http://`
values), `CustomBinariesController`, `MdmController`, `SelfServiceAppsController`,
and `AgentHub.GetServerUrl()`.

### `appsettings.Production.json.example` accuracy

File: `Server/appsettings.Production.json.example` (guide comment, lines 76–86).

| Claim in example | Verdict |
|---|---|
| "KnownProxies (Settings page): list LB/proxy IPs so ForwardedHeaders and rate limiting attribute the correct client IP" | ✅ Accurate — DB setting, consumed at `Program.cs` lines 431–441; rate limiter keys on `Connection.RemoteIpAddress` (`Program.cs` line 510), which forwarded headers rewrite. |
| "In docker-compose, also set `ApplicationOptions__DockerGatewayIp`" | ✅ Accurate mechanism (env var `Zepwire_ApplicationOptions__DockerGatewayIp` / appsettings `ApplicationOptions:DockerGatewayIp`). ⚠️ The shipped `docker-compose/docker-compose.yml` does **not** set it (only `Zepwire_ApplicationOptions__DbProvider`, line 70) — operators must add it. The compose network gateway is `172.28.0.1` (subnet `172.28.0.0/16`, lines 1–8), matching the example's `"DockerGatewayIp": "172.28.0.1"`. |
| "If neither is set, only loopback proxies are trusted and a startup warning is logged" | ✅ Accurate (`Program.cs` lines 787–806). |
| "behind a loopback reverse proxy every client appears as loopback, which also affects LocalOnlyFilter endpoints — restrict those at the proxy or expose them only on loopback" | ✅ Accurate (`LocalOnlyFilter.cs` lines 11–16). |
| "ServerUrl (Settings page): set to your public base URL… Invite and email-confirmation links prefer this over the request Host header, preventing host-header injection into emails" | ⚠️ **Half accurate.** Invite links: yes (`OrganizationManagementController.cs` lines 944–946). Email-confirmation links: **no** — `LoginController.cs` line 273 always uses `Request.Host`. The host-header-injection protection therefore does not cover confirmation emails today. |
| `ApplicationOptions` block in the JSON body (`DbProvider`, `DockerGatewayIp`, `EnableSwaggerInProduction`, `UseHsts`, `RedirectToHttps`, `TrustedCorsOrigins`) | ⚠️ Mixed. `DbProvider`/`DockerGatewayIp` are real `ApplicationOptions` keys. `EnableSwaggerInProduction`, `UseHsts`, `RedirectToHttps`, `TrustedCorsOrigins` are **SettingsModel (DB) properties**, not `ApplicationOptions` — the guide text itself correctly says these are set on the Settings page, but placing them under `ApplicationOptions` in the JSON body is misleading; they will be ignored there. |

## Production checklist

### 1. Set `KnownProxies` (Settings page → database-backed)

- [ ] List the IP(s) of your load balancer / reverse proxy / ingress that
      terminate client connections and set `X-Forwarded-For`/`X-Forwarded-Proto`.
- [ ] One IP per entry; only literal IPs parse (`IPAddress.TryParse`) —
      hostnames and CIDR ranges are silently ignored. There is no
      `KnownNetworks` setting; do not expect subnet entries to work.
- [ ] Restart the server after changing it — `Program.cs` reads settings
      once at startup (line 236) and bakes them into
      `ForwardedHeadersOptions`.

### 2. Set `DockerGatewayIp` (docker-compose deployments)

- [ ] Add to the `zepwire` service environment in
      `docker-compose/docker-compose.yml`:
      `Zepwire_ApplicationOptions__DockerGatewayIp=172.28.0.1`
      (use your actual bridge gateway; the shipped compose network uses
      subnet `172.28.0.0/16` with gateway `172.28.0.1`).
- [ ] This covers the case where the proxy/LB reaches the container via the
      Docker bridge gateway. It is **in addition to**, not instead of,
      `KnownProxies` when the proxy has its own IP.
- [ ] Confirm the startup warning is gone after restart (see verification).

### 3. Set `ServerUrl` (Settings page → database-backed)

- [ ] Set to the public base URL, e.g. `https://YOUR_DOMAIN.COM`
      (no trailing path; trailing slash is trimmed for invite links).
- [ ] Effect today: org invite emails (and installer/MDM/self-service URLs)
      use it instead of the request Host. **Email-confirmation links still
      use `Request.Host`** — until that gap is fixed, confirmation emails
      are only as trustworthy as the Host header the proxy passes through;
      ensure your proxy validates/overwrites `Host`.
- [ ] Prefer `https://` — non-loopback `http://` ServerUrl values are
      upgraded to HTTPS for installer URLs (F-02), but invite links use the
      configured value as-is.

### 4. Verify `X-Forwarded-For` handling

- [ ] `ForwardLimit = 2`: at most two proxy hops are trusted. If your chain
      is client → CDN → LB → app (3 hops), the leftmost entries are dropped
      and attribution may be off by one hop — simplify the chain or accept
      the approximation. Do not raise the limit blindly: it also widens
      spoofing surface if an untrusted hop can inject headers.
- [ ] Ensure only the configured proxies can reach the app directly;
      anyone who can connect to Kestrel directly and send
      `X-Forwarded-For` from a trusted proxy IP can spoof client IPs
      (rate-limit/ban/audit attribution). The shipped compose file binds
      `127.0.0.1:5000:5000` — keep direct exposure loopback-only.
- [ ] Rate limiting (login/register/scripting policies,
      `Program.cs` lines 510–530) and audit/security logs key on
      `Connection.RemoteIpAddress`, i.e. the forwarded client IP **only if**
      the immediate peer is a trusted proxy.

### 5. `LocalOnlyFilter` caveat behind a loopback proxy

- [ ] `GET /api/HealthCheck` is loopback-only by `RemoteIpAddress`. Behind
      a same-host (loopback) reverse proxy, **every** proxied request looks
      loopback and passes the filter — including remote attackers.
- [ ] Mitigations: restrict `/api/HealthCheck` at the proxy (allow only
      your health-check source), or expose it only on a loopback-bound
      listener, or rely on `GET /health` (unauthenticated, not filtered)
      for external probes and block `/api/HealthCheck` at the edge.
- [ ] The same reasoning applies in reverse: with `KnownProxies` correctly
      set to a non-loopback proxy, `RemoteIpAddress` becomes the real
      client IP and the filter works as intended — but then Docker's
      in-network healthcheck must originate from loopback/the gateway,
      not via the public proxy path.

### 6. Verification steps

```powershell
# 1) Startup log: warning must be ABSENT once KnownProxies or DockerGatewayIp is set.
#    Look for: "ForwardedHeaders is enabled but no known proxies are configured"
#    (Program.cs lines 801-805). Present = forwarded headers not trusted.

# 2) Spoofed-header probe against a trusted-proxy path:
#    From outside, send a forged X-Forwarded-For; it must NOT become the
#    attributed client IP unless the request arrived via a configured proxy.
curl.exe -i https://YOUR_DOMAIN.COM/health -H "X-Forwarded-For: 203.0.113.99"

# 3) Real client attribution: make a request through the proxy and confirm
#    the audit/security log lines show YOUR client IP, not the proxy IP.
#    Relevant log sites keying on RemoteIpAddress include:
#      - rate-limit rejections (Program.cs line 510 partition key)
#      - ApiAuthorizationFilter / ExpiringTokenFilter / RequiresPermissionAttribute logs
#      - AgentHub / DesktopHub / ViewerHub connection logs
#    Grep server logs for your public IP after a login attempt.

# 4) LocalOnlyFilter probe (expect 401 from a non-loopback source):
curl.exe -i https://YOUR_DOMAIN.COM/api/HealthCheck
#    Expect 401 when called remotely; 204 only from loopback on the host:
curl.exe -i http://127.0.0.1:5000/api/HealthCheck

# 5) Email link check: trigger an org invite and an account confirmation;
#    invite links must use ServerUrl, confirmation links currently use the
#    request Host (known gap) — verify the Host your proxy forwards is the
#    public host name, and that a forged Host header is overwritten by the proxy.
```

- [ ] All five checks pass; record the date and the configured
      `KnownProxies` / `DockerGatewayIp` / `ServerUrl` values in the
      deployment notes (values only — no secrets).

## Code gaps / recommendations (no code changes made)

1. **Email-confirmation links ignore `ServerUrl`** —
   `LoginController.SendEmailConfirmationAsync` (`LoginController.cs`
   line 273) builds the callback from `Request.Scheme`/`Request.Host`
   unconditionally, unlike the invite flow. Recommendation: apply the same
   `ServerUrl`-preferred pattern as `OrganizationManagementController`
   lines 944–946, and correct the `appsettings.Production.json.example`
   claim that confirmation links already prefer `ServerUrl`.
2. **Example JSON body mixes config sections** — `UseHsts`,
   `RedirectToHttps`, `EnableSwaggerInProduction`, `TrustedCorsOrigins`
   under `ApplicationOptions` are ignored there (they are DB settings).
   Recommendation: move them out of the JSON body into the guide comment
   only, or annotate clearly.
3. **Shipped `docker-compose.yml` does not set `DockerGatewayIp`** —
   operators following the example file alone will still hit the startup
   warning and loopback-only trust. Recommendation: add
   `Zepwire_ApplicationOptions__DockerGatewayIp=172.28.0.1` to the compose
   `zepwire` service environment (matching its `172.28.0.0/16` network).
4. **Settings are read once at startup for proxy wiring** — changing
   `KnownProxies` in the Settings page has no effect until restart, with
   no in-app indication. Recommendation: document the restart requirement
   in the Settings UI/help text (done in this runbook), or re-read settings
   when they change.
5. **Unparseable `KnownProxies` entries fail silently** (`Program.cs`
   lines 433–440). Recommendation: log a warning per skipped entry so a
   hostname/CIDR typo is visible at startup instead of silently degrading
   to loopback-only trust.
6. **`ForwardLimit = 2` is hardcoded** — deployments with longer proxy
   chains (CDN + LB + ingress) will mis-attribute. Recommendation: make it
   a documented `ApplicationOptions` value with a safe default of 2.
