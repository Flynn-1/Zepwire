# Zepwire

Zepwire is a cloud-hosted Remote Monitoring and Management (RMM) platform for MSPs and IT teams. It combines remote desktop control, endpoint monitoring, script automation, patch and software inventory, and multi-tenant administration in a single SaaS product — manage fleets of Windows, macOS, and Linux devices from one web console.

## Platform Overview

- **Zepwire Server** — ASP.NET Core (.NET 10) backend: REST APIs, SignalR hubs for real-time signaling, WebRTC-based remote sessions, identity with email confirmation and TOTP two-factor authentication, and per-organization tenant isolation enforced at the data layer.
- **Zepwire Web UI** — React 19 / Vite / TypeScript console for technicians: device inventory, remote sessions, script execution, session recordings, alerts, and organization/user administration.
- **Zepwire Agent** — self-contained endpoint agent (Windows, macOS, Linux) for screen capture, remote input, file transfer, terminal access, telemetry, and unattended sessions. Windows screen capture uses Direct3D 11 (Vortice) with a GDI fallback.
- **Desktop clients** — Avalonia-based technician apps for Windows, macOS, and Linux.

## Key Capabilities

- Remote desktop with live streaming, multi-monitor support, and encrypted session recordings (AES-GCM; legacy recordings are refused)
- Multi-tenant organizations with role-based access control (server admins, org admins, technicians)
- Script library and scheduled execution, software/hardware inventory, alerting webhooks
- Email-confirmed accounts, TOTP 2FA with replay protection, rate-limited authentication endpoints
- Self-contained agent publishing — endpoints need no .NET runtime installed

## Architecture

The codebase separates OS-specific implementations from shared logic for maximum reuse with native capabilities per platform. See [Architecture](architecture.md) for details.

| Area | Technology |
|---|---|
| Server | ASP.NET Core (.NET 10), EF Core (SQLite / PostgreSQL / SQL Server), SignalR |
| Web UI | React 19, Vite, TypeScript, Tailwind CSS |
| Desktop | Avalonia 11, SkiaSharp |
| Screen capture (Windows) | Vortice Direct3D 11 / DXGI |
| Packaging | WiX MSI (Windows), pkg (macOS), deb/tar (Linux), Docker |

## Development

Prerequisites: .NET 10 SDK (pinned in `global.json`), Node.js 22+.

```bash
# Build the full solution
dotnet build Zepwire.sln

# Run backend tests (Server 231, Shared 8, E2E 51)
dotnet test Tests/Server.Tests/Server.Tests.csproj
dotnet test Tests/Shared.Tests/Shared.Tests.csproj
dotnet test Tests/E2E.Tests/E2E.Tests.csproj

# Frontend
cd Zepwire.Web
npm ci
npm run lint
npx tsc --noEmit
npm test
npm run build
```

Build scripts per platform:

- **Windows**: `build-all.ps1` (publishes Agent + Updater self-contained, then builds the MSI installer), `build-msi.ps1`
- **macOS**: `build-macos-desktop.sh`, `build-macos-pkg.sh`
- **Linux**: `build-deb.ps1`, `build-bin.ps1`, `pack-agents.ps1`

Docker (server + database):

```bash
cd docker-compose
docker compose up -d
```

## Documentation

- [Architecture Overview](architecture.md)
- [Security Model](security.md)
- [Role-Based Access Control (RBAC)](RBAC.md)
- [Agent Architecture](Agents.md)
- [Web UI Design & Tabs](design.md)
- [Core Features](features.md)
- [Functions & API Reference](functions.md)
- [Production Checks](production-checks/) — pre-launch runbooks (unconfirmed users, legacy recordings, proxy settings)

## License

Zepwire is proprietary commercial software, offered in two deployment models under a single license with two schedules (see `LICENSE`):

- **Cloud (Schedule A)** — hosted by Zepwire; multi-tenant SaaS billed per device/user. Customers get access only; updates roll out automatically.
- **On-Premise (Schedule B)** — self-hosted by the customer under a signed license key (edition, expiry, device/user caps) with a 30-day offline grace period; billed annually, updates and support while the subscription is active.

All rights reserved. No copying, modification, derivative works, or third-party hosting without a valid subscription or written agreement.
