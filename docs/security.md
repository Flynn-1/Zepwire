# Security Architecture

Security in Zepwire is implemented at multiple layers, encompassing authentication, authorization, encrypted transit, tenant isolation, and granular access controls. This ensures that remote access and sensitive data operations remain isolated and protected.

## Authentication Mechanisms

1. **Cookie-Based Sessions**: The primary mechanism for Web UI users is ASP.NET Core Identity cookie authentication. Accounts must confirm their email before sign-in (`RequireConfirmedAccount`); the first registered user is auto-confirmed as bootstrap. Confirmation links prefer the configured `ServerUrl` over the request Host to prevent host-header poisoning.
2. **Two-Factor Authentication (2FA)**: TOTP-based second factor enforced via `TwoFactorRequiredHandler`. Codes are single-use: a replay cache (SHA-256 of user + code, 3-minute TTL) rejects reused codes. Password-only 2FA disable is rejected when 2FA is enabled.
3. **API Keys & Tokens**: The REST API exposes programmatic access through API Keys (`ApiAuthorizationFilter`), managed via the `ApiKeysController`. Secrets are stored hashed and verified with constant-time comparison.
4. **Agent Authentication**: Agents authenticate with the server using unique identifiers and pre-shared connection keys (device tokens).
5. **Confirmation management**: `POST /api/Login/ResendConfirmation` always returns the same generic response (no account enumeration) and only emails existing unconfirmed users; `POST /api/Login/AdminConfirmEmail` lets server admins confirm a user manually.

## Tenant Isolation

- EF Core query filters scope 22 entities by `OrganizationId`; the ambient tenant is resolved by `TenantContextMiddleware` (HTTP) and per-invocation in `ViewerHub` (SignalR), failing closed (403 / connection abort) for authenticated users whose tenant cannot be resolved.
- Org admins may target their home org or a validated direct child org (`X-OrganizationId`); server/root admins are unrestricted by design.
- User lookups normalize with NFKC + invariant casing to prevent Unicode-based identity confusion.

## Data in Transit (Encryption)

- **HTTPS/TLS**: All web traffic and REST API calls are transmitted over HTTPS.
- **WebRTC & DTLS**: Remote control and screen sharing utilize WebRTC, meaning peer-to-peer data channels (for input/file transfer) and media streams (for video) are encrypted end-to-end using DTLS (Datagram Transport Layer Security) and SRTP.
- **SignalR (WSS)**: The signaling channel used for connection brokering, chat, and agent heartbeats operates over Secure WebSockets (WSS). Hubs validate the `Origin` header (same-origin or configured trusted origins).

## Recordings Encryption

- Session recordings are encrypted at rest with AES-GCM (v2 format, per-organization keys derived from the master secret). The legacy AES-CBC v1 format — whose key was derivable from the public org ID — is refused outright; there is no migration path.
- `GetDecryptedStream` refuses paths resolving outside the recordings directory and rebuilds the path from sanitized segments (defense in depth).
- The recordings listing classifies files by header (`isLegacy`/`playable`); legacy files are shown with a disabled Legacy badge instead of Play/Download.

## Transport Hardening

- Kestrel HTTP/2 stream limits (`MaxStreamsPerConnection = 100`) mitigate rapid-reset style abuse.
- `Cache-Control: no-store` on `/api/*`; hashed static assets are immutable.
- Forwarded-headers handling is documented in `docs/production-checks/proxy-settings.md` — configure `KnownProxies`/`KnownNetworks` when behind a reverse proxy, or spoofed `X-Forwarded-*` headers can poison client IPs and generated URLs.

## Security Posture & Auditing

- **Security Audit Logs**: Zepwire maintains a robust audit trail via `SecurityAuditController` and `EventLogsController`. Every login attempt, script execution, and remote control session is logged.
- **System Change Logs**: Tracks modifications to critical system configurations.
- **Data Deletion Requests**: Complies with privacy standards by facilitating automated data deletion workflows.
- **Continuous checks**: CI runs Gitleaks secret scanning, CodeQL analysis, `npm audit` (high-severity gate), and `dotnet list package --vulnerable` on every pull request to `main`.

## End-to-End Protections

- **Interactive Prompts**: When a technician attempts to connect, the agent can prompt the end-user for access (Prompt for Access), preventing silent surveillance.
- **Input Blocking**: End-user can retain control; administrators can configure whether the technician is allowed to override end-user input.
