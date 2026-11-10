# Security Architecture

Security in Zepwire is implemented at multiple layers, encompassing authentication, authorization, encrypted transit, and granular access controls. This ensures that remote access and sensitive data operations remain isolated and protected.

## Authentication Mechanisms

1. **Cookie-Based Sessions**: The primary mechanism for Web UI users is ASP.NET Core Cookie Authentication. The cookie (`ZepwireAuthSession`) utilizes a `DistributedTicketStore`, allowing the auth state to persist across multiple, load-balanced server instances.
2. **Two-Factor Authentication (2FA)**: Enforced via `TwoFactorRequiredHandler`. Users must authenticate with a second factor (e.g., TOTP) before being granted high-level access to remote devices.
3. **API Keys & Tokens**: The REST API exposes programmatic access through API Keys (`ApiAuthorizationFilter`), managed via the `ApiKeysController`. This allows third-party integrations and headless scripts to interact securely.
4. **Agent Authentication**: Agents authenticate with the server using unique identifiers and pre-shared connection keys.

## Data in Transit (Encryption)

- **HTTPS/TLS**: All web traffic and REST API calls are transmitted over HTTPS.
- **WebRTC & DTLS**: Remote control and screen sharing utilize WebRTC, meaning peer-to-peer data channels (for input/file transfer) and media streams (for video) are encrypted end-to-end using DTLS (Datagram Transport Layer Security) and SRTP.
- **SignalR (WSS)**: The signaling channel used for connection brokering, chat, and agent heartbeats operates over Secure WebSockets (WSS).

## Security Posture & Auditing

- **Security Audit Logs**: Zepwire maintains a robust audit trail via `SecurityAuditController` and `EventLogsController`. Every login attempt, script execution, and remote control session is logged.
- **System Change Logs**: Tracks modifications to critical system configurations.
- **Data Deletion Requests**: Complies with privacy standards by facilitating automated data deletion workflows.

## End-to-End Protections

- **Interactive Prompts**: When a technician attempts to connect, the agent can prompt the end-user for access (Prompt for Access), preventing silent surveillance.
- **Input Blocking**: End-user can retain control; administrators can configure whether the technician is allowed to override end-user input.

