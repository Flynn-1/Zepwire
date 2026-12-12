# Zepwire Platform Analysis & System Architecture Report

> **Product**: Zepwire Enterprise Remote Monitoring & Management (RMM)  
> **Version**: `7.8.0`  
> **Target Framework**: .NET 10 (C# 14) & React 19 (TypeScript 5.8) — updated from .NET 8 in Dec 2026  
> **Analysis Date**: October 2026 (framework references updated 2026-12-11)  
> **Evaluation Status**: Full-Spectrum Codebase & Dependency Audit

> **Currency note (2026-12-11):** Since this audit, the platform moved to .NET 10 (Microsoft packages 10.0.16, PowerShell SDK 7.6.11, Roslyn 5.12.0), replaced SharpDX with Vortice.Direct3D11/DXGI 3.8.3 for Windows capture, replaced Swashbuckle with the built-in OpenAPI generator (`/openapi`), activated EF Core tenant query filters with hub-level scoping, removed the legacy AES-CBC recording format, and switched agents to self-contained publishing. Test suites now stand at Server.Tests 231, Shared.Tests 8, E2E.Tests 51. Findings below are preserved as the October 2026 record.

---

## Executive Summary

**Zepwire** is a self-hosted, enterprise-grade Remote Monitoring and Management (RMM) and remote support platform. It serves as an on-premises, cloud-independent alternative to commercial solutions such as ConnectWise ScreenConnect, TeamViewer, Datto RMM, and ManageEngine Endpoint Central.

### Core Value Proposition
- **Sovereign Control**: 100% self-hosted with zero mandatory third-party cloud dependencies.
- **Cross-Platform Endpoint Parity**: Supports Windows (`net10.0-windows` service), Linux (`systemd` daemon), and macOS (`launchd` daemon + user GUI session agent).
- **Sub-Second Remote Interaction**: Hybrid WebRTC P2P direct streaming with canvas-rendered WebP / frame-stream fallback via ASP.NET Core SignalR.
- **Zero-Trust Role-Based Access Control (RBAC)**: Fine-grained permission system covering 39 distinct atomic actions, hierarchical role administration, and multi-tenant isolation.
- **Enterprise Automation & Remediation**: Background script dispatch via PowerShell Core SDK and system shells, event-driven remediation policies, patch management, and automated offline device alerting.

---

## Architectural Blueprint & System Topology

The platform comprises an ASP.NET Core 10 Web API server, a React 19 SPA management console, native background agents running as daemons, desktop screen-capture engines, and an Avalonia UI tray application.

```mermaid
flowchart TD
    subgraph ClientTier ["Operator & Admin Tier"]
        AdminBrowser["React 19 Admin SPA\n(Vite 8 + TailwindCSS 4)\nBrowser WebRTC / SignalR"]
        TrayApp["Desktop.UI (Avalonia UI)\nMenu Bar Tray / User Chat"]
    end

    subgraph ServerTier ["Server & Orchestration Tier"]
        API["ASP.NET Core 10 Web API\n[40 REST Controllers]"]
        AgentHub["SignalR: /hubs/service\n(MessagePack Protocol)"]
        ViewerHub["SignalR: /hubs/viewer\n(WebRTC Signaling)"]
        DesktopHub["SignalR: /hubs/desktop\n(Frame & Input Relay)"]
        BackgroundWorkers["Background Workers\n(Alerts, Scripts, Webhooks, Backups)"]
        
        API --- AgentHub
        API --- ViewerHub
        API --- DesktopHub
        API --- BackgroundWorkers
    end

    subgraph DataTier ["Persistence & Distributed State"]
        PrimaryDB[("Primary Database\n(SQLite / PostgreSQL / SQL Server)")]
        RedisStore[("Redis (Optional)\nBackplane + Cache + Signaling")]
    end

    subgraph AgentTier ["Managed Endpoint Tier"]
        AgentWin["Windows Agent\n(Windows Service)"]
        AgentMac["macOS Agent\n(launchd Daemon)"]
        AgentLin["Linux Agent\n(systemd Daemon)"]
        
        CaptureWin["Desktop.Win\n(DXGI / GDI / WinForms)"]
        CaptureMac["Desktop.Mac + Native\n(ScreenCaptureKit / CoreGraphics)"]
        CaptureLin["Desktop.Linux\n(X11 / XShm)"]
    end

    AdminBrowser -- "REST API (Session / API Key)" --> API
    AdminBrowser -- "WebRTC P2P Video" <--> CaptureWin
    AdminBrowser -- "WebRTC P2P Video" <--> CaptureMac
    AdminBrowser -- "WebRTC P2P Video" <--> CaptureLin
    AdminBrowser -- "Signaling & Input" --> ViewerHub

    AgentWin -- "Heartbeat / Telemetry" --> AgentHub
    AgentMac -- "Heartbeat / Telemetry" --> AgentHub
    AgentLin -- "Heartbeat / Telemetry" --> AgentHub

    CaptureWin -- "Frame Stream Relay" --> DesktopHub
    CaptureMac -- "Frame Stream Relay" --> DesktopHub
    CaptureLin -- "Frame Stream Relay" --> DesktopHub

    API --> PrimaryDB
    API --> RedisStore
```

---

## Detailed Subsystem & Project Breakdown

### 1. [`Server`](file:///Users/samflynn/Documents/zepwire/Server) — ASP.NET Core 10 Backend

The server is the central nervous system of Zepwire. It handles authentication, REST management APIs, real-time SignalR hubs, data persistence, and background automation loops.

- **Entry Point**: [`Server/Program.cs`](file:///Users/samflynn/Documents/zepwire/Server/Program.cs) (~1,200 lines) configures DI, middleware pipelines, rate-limiting policies, database migration hooks, Serilog logging, and SignalR hub endpoints.
- **REST API Layer**: 40 specialized controllers inheriting from `ControllerBase`:
  - [`LoginController.cs`](file:///Users/samflynn/Documents/zepwire/Server/API/LoginController.cs): Session authentication, registration, TOTP 2FA enrollment/verification, password resets.
  - [`DevicesController.cs`](file:///Users/samflynn/Documents/zepwire/Server/API/DevicesController.cs): Endpoint registration, telemetry updates, group assignments, filtering.
  - [`RemoteControlController.cs`](file:///Users/samflynn/Documents/zepwire/Server/API/RemoteControlController.cs): Session token generation, unattended/attended connection brokering.
  - [`ScriptingController.cs`](file:///Users/samflynn/Documents/zepwire/Server/API/ScriptingController.cs) & [`ScriptsApiController.cs`](file:///Users/samflynn/Documents/zepwire/Server/API/ScriptsApiController.cs): Ad-hoc script execution, script template library, scheduled task bindings.
  - [`FileManagerController.cs`](file:///Users/samflynn/Documents/zepwire/Server/API/FileManagerController.cs): Remote directory navigation, file streaming, chunked uploads.
  - [`OrganizationManagementController.cs`](file:///Users/samflynn/Documents/zepwire/Server/API/OrganizationManagementController.cs): Multi-tenant organization boundaries, team memberships, and RBAC matrix storage.
  - [`RemediationController.cs`](file:///Users/samflynn/Documents/zepwire/Server/API/RemediationController.cs) & [`AlertsController.cs`](file:///Users/samflynn/Documents/zepwire/Server/API/AlertsController.cs): Policy mapping from alert triggers to script remediation routines.
- **Real-Time SignalR Hubs**:
  - [`AgentHub.cs`](file:///Users/samflynn/Documents/zepwire/Server/Hubs/AgentHub.cs): Endpoint command channel utilizing MessagePack protocol for high efficiency.
  - [`ViewerHub.cs`](file:///Users/samflynn/Documents/zepwire/Server/Hubs/ViewerHub.cs): Browser WebRTC signaling and viewer session coordination.
  - [`DesktopHub.cs`](file:///Users/samflynn/Documents/zepwire/Server/Hubs/DesktopHub.cs): Bidirectional screen capture frame streaming and remote mouse/keyboard input injection.
- **Multi-Database Support**: Implemented via Entity Framework Core with dynamic runtime provider selection ([`SqliteDbContext.cs`](file:///Users/samflynn/Documents/zepwire/Server/Data/SqliteDbContext.cs), [`PostgreSqlDbContext.cs`](file:///Users/samflynn/Documents/zepwire/Server/Data/PostgreSqlDbContext.cs), and [`SqlServerDbContext.cs`](file:///Users/samflynn/Documents/zepwire/Server/Data/SqlServerDbContext.cs)) based on `ApplicationOptions:DbProvider`.
- **Background Dispatchers & Workers**:
  - [`ScriptScheduler.cs`](file:///Users/samflynn/Documents/zepwire/Server/Services/ScriptScheduler.cs) & [`ScriptDispatchJobWorker.cs`](file:///Users/samflynn/Documents/zepwire/Server/Services/ScriptDispatchJobWorker.cs): Queued channel-based script dispatching.
  - [`AlertMonitoringService.cs`](file:///Users/samflynn/Documents/zepwire/Server/Services/AlertMonitoringService.cs): Heartbeat evaluator raising alerts when endpoints disconnect for >10 minutes.
  - [`WebhookDispatcherService.cs`](file:///Users/samflynn/Documents/zepwire/Server/Services/WebhookDispatcherService.cs): HMAC-SHA256 signed outbound event broadcaster.
  - [`BackupService.cs`](file:///Users/samflynn/Documents/zepwire/Server/Services/BackupService.cs) & [`DataCleanupService.cs`](file:///Users/samflynn/Documents/zepwire/Server/Services/DataCleanupService.cs): Automated maintenance, log retention enforcement, and database snapshotting.

---

### 2. [`Shared`](file:///Users/samflynn/Documents/zepwire/Shared) — Core Domain Entities & Abstractions

A target-agnostic shared library (.NET 10) referenced by Server, Agent, and Desktop projects:

- **Entity Models**: 28 EF Core POCO entities including [`Device.cs`](file:///Users/samflynn/Documents/zepwire/Shared/Entities/Device.cs) (50+ telemetry attributes), [`Organization.cs`](file:///Users/samflynn/Documents/zepwire/Shared/Entities/Organization.cs), [`ZepwireUser.cs`](file:///Users/samflynn/Documents/zepwire/Shared/Entities/ZepwireUser.cs), [`SavedScript.cs`](file:///Users/samflynn/Documents/zepwire/Shared/Entities/SavedScript.cs), [`ScriptSchedule.cs`](file:///Users/samflynn/Documents/zepwire/Shared/Entities/ScriptSchedule.cs), [`Alert.cs`](file:///Users/samflynn/Documents/zepwire/Shared/Entities/Alert.cs), [`RemediationPolicy.cs`](file:///Users/samflynn/Documents/zepwire/Shared/Entities/RemediationPolicy.cs), and [`WebhookEndpoint.cs`](file:///Users/samflynn/Documents/zepwire/Shared/Entities/WebhookEndpoint.cs).
- **Client Hub Interfaces**: [`IAgentHubClient.cs`](file:///Users/samflynn/Documents/zepwire/Shared/Interfaces/IAgentHubClient.cs), [`IViewerHubClient.cs`](file:///Users/samflynn/Documents/zepwire/Shared/Interfaces/IViewerHubClient.cs), and [`IDesktopHubClient.cs`](file:///Users/samflynn/Documents/zepwire/Shared/Interfaces/IDesktopHubClient.cs) enforce contract consistency across both client and server SignalR implementations.
- **DTOs & Messaging**: Binary serializers and strongly typed messages for screen frames, audio packets, clipboard events, and remote input events.

---

### 3. [`Agent`](file:///Users/samflynn/Documents/zepwire/Agent) — Cross-Platform Background Daemon

The endpoint agent is a lightweight background service maintaining an active, persistent WebSocket connection to `/hubs/service`:

- **Execution Model**: Bootstraps via Microsoft Generic Host [`Agent/Program.cs`](file:///Users/samflynn/Documents/zepwire/Agent/Program.cs) as a Windows Service (`Microsoft.Extensions.Hosting.WindowsServices`), Linux systemd daemon (`Microsoft.Extensions.Hosting.Systemd`), or macOS launchd daemon.
- **Connection Pipeline**: [`AgentHubConnection.cs`](file:///Users/samflynn/Documents/zepwire/Agent/Services/AgentHubConnection.cs) manages reconnect exponential backoff, TLS handshake negotiation, and command dispatching.
- **Scripting Engine**:
  - [`PsCoreShell.cs`](file:///Users/samflynn/Documents/zepwire/Agent/Services/PsCoreShell.cs): In-process execution via Microsoft PowerShell SDK 7.4.
  - [`ExternalScriptingShell.cs`](file:///Users/samflynn/Documents/zepwire/Agent/Services/ExternalScriptingShell.cs): External process execution via `cmd.exe`, `/bin/bash`, or `/bin/zsh`.
- **Interactive PTY Terminal**: [`InteractiveTerminalService.cs`](file:///Users/samflynn/Documents/zepwire/Agent/Services/InteractiveTerminalService.cs) wraps native pseudo-terminals via `Porta.Pty` to deliver a real VT100 interactive shell over SignalR to the browser.
- **Endpoint Telemetry & Maintenance**:
  - Hardware, CPU, memory, disk, network, and GPU sampling ([`CpuUtilizationSampler.cs`](file:///Users/samflynn/Documents/zepwire/Agent/Services/CpuUtilizationSampler.cs)).
  - Package manager querying via [`WingetService.cs`](file:///Users/samflynn/Documents/zepwire/Agent/Services/WingetService.cs) and Windows Update COM integration ([`WindowsUpdateService.cs`](file:///Users/samflynn/Documents/zepwire/Agent/Services/WindowsUpdateService.cs)).
  - Wake-on-LAN packet generation ([`WakeOnLanService.cs`](file:///Users/samflynn/Documents/zepwire/Agent/Services/WakeOnLanService.cs)).
  - Peer-to-peer LAN cache discovery ([`PeerToPeerCacheService.cs`](file:///Users/samflynn/Documents/zepwire/Agent/Services/PeerToPeerCacheService.cs)) for bandwidth-efficient multi-device software distribution.
- **Local Persistence**: Agent-side SQLite database (`Agent.db`) caching offline script executions and state transitions.

---

### 4. `Desktop.*` — Remote Control & Capture Subsystem

Screen capture and user input injection require OS-level privileges and APIs tailored to each platform's display server:

| Subproject | Target OS | Capture API | Input Injection | Key Files |
|---|---|---|---|---|
| [`Desktop.Win`](file:///Users/samflynn/Documents/zepwire/Desktop.Win) | Windows | DirectX Desktop Duplication (DXGI) / GDI BitBlt | `SendInput` Win32 API | ScreenCapturerWin.cs, Win32Interop.cs |
| [`Desktop.Linux`](file:///Users/samflynn/Documents/zepwire/Desktop.Linux) | Linux | X11 XShm (Shared Memory) / XGetImage | `XTestFakeKeyEvent`, `XTestFakeMotionEvent` | ScreenCapturerLinux.cs, X11Interop.cs |
| [`Desktop.Mac`](file:///Users/samflynn/Documents/zepwire/Desktop.Mac) & [`Desktop.Native`](file:///Users/samflynn/Documents/zepwire/Desktop.Native) | macOS | ScreenCaptureKit (`SCStream`) + CoreGraphics fallback | `CGEventCreateMouseEvent`, `CGEventCreateKeyboardEvent` | [`MacCapturer.m`](file:///Users/samflynn/Documents/zepwire/Desktop.Native/Mac/MacCapturer.m), [`Desktop.Mac/Program.cs`](file:///Users/samflynn/Documents/zepwire/Desktop.Mac/Program.cs) |
| [`Desktop.Shared`](file:///Users/samflynn/Documents/zepwire/Desktop.Shared) | Cross-Platform | WebRTC Native Pipeline & WebP frame encoder | Abstracted Input Provider | [`ScreenCaster.cs`](file:///Users/samflynn/Documents/zepwire/Desktop.Shared/Services/ScreenCaster.cs), [`DesktopHubConnection.cs`](file:///Users/samflynn/Documents/zepwire/Desktop.Shared/Services/DesktopHubConnection.cs) |
| [`Desktop.UI`](file:///Users/samflynn/Documents/zepwire/Desktop.UI) | Cross-Platform | Avalonia UI | Cross-platform tray icon, notifications, chat dialog | [`App.axaml.cs`](file:///Users/samflynn/Documents/zepwire/Desktop.UI/App.axaml.cs) |

---

### 5. [`Zepwire.Web`](file:///Users/samflynn/Documents/zepwire/Zepwire.Web) — React 19 Admin SPA

The frontend is a modern single-page application built with Vite 8, React 19, TailwindCSS v4, and Lucide React icons.

- **Routing & State**: [`App.tsx`](file:///Users/samflynn/Documents/zepwire/Zepwire.Web/src/App.tsx) (~1,100 lines) coordinates view navigation, user authentication status, top-level tabs, error boundaries, and permission resolution.
- **Key Administrative Views**:
  - [`DashboardView.tsx`](file:///Users/samflynn/Documents/zepwire/Zepwire.Web/src/components/DashboardView.tsx): Fleet statistics, online status gauges, quick actions.
  - [`InventoryView.tsx`](file:///Users/samflynn/Documents/zepwire/Zepwire.Web/src/components/InventoryView.tsx): Full device table with multi-criteria filtering, bulk actions, remote access triggers.
  - [`HardwareDetailsView.tsx`](file:///Users/samflynn/Documents/zepwire/Zepwire.Web/src/components/HardwareDetailsView.tsx): Deep per-device audit (CPU, storage, processes, services, event logs, network interfaces).
  - [`ScriptsView.tsx`](file:///Users/samflynn/Documents/zepwire/Zepwire.Web/src/components/ScriptsView.tsx): Monaco/syntax script editor, execution output stream, scheduler.
  - [`RemoteControlView.tsx`](file:///Users/samflynn/Documents/zepwire/Zepwire.Web/src/components/RemoteControlView.tsx): Browser-based multi-monitor viewer canvas with latency indicators and clipboard sync.
  - [`UserManagementView.tsx`](file:///Users/samflynn/Documents/zepwire/Zepwire.Web/src/components/UserManagementView.tsx): Dynamic RBAC permission grid with rank-based hierarchy restrictions.
- **Viewer Engine Architecture** ([`Zepwire.Web/src/lib/viewer-engine/`](file:///Users/samflynn/Documents/zepwire/Zepwire.Web/src/lib/viewer-engine)):
  - [`ViewerHubConnection.ts`](file:///Users/samflynn/Documents/zepwire/Zepwire.Web/src/lib/viewer-engine/ViewerHubConnection.ts): SignalR client negotiating WebRTC peer connections.
  - [`CaptureProcessor.ts`](file:///Users/samflynn/Documents/zepwire/Zepwire.Web/src/lib/viewer-engine/CaptureProcessor.ts): HTML5 2D canvas frame renderer for fallback WebP streams.
  - [`InputEventHandlers.ts`](file:///Users/samflynn/Documents/zepwire/Zepwire.Web/src/lib/viewer-engine/InputEventHandlers.ts): Translates browser mouse/keyboard gestures to desktop coordinates with touch/drag support.
  - [`FileTransferService.ts`](file:///Users/samflynn/Documents/zepwire/Zepwire.Web/src/lib/viewer-engine/FileTransferService.ts): Drag-and-drop remote file transfer directly inside the remote control view.

---

### 6. Packaging & Deployment Ecosystem

- **Windows**: WiX-based MSI installer generation ([`Setup/Product.wxs`](file:///Users/samflynn/Documents/zepwire/Setup/Product.wxs), [`Setup/AgentProduct.wxs`](file:///Users/samflynn/Documents/zepwire/Setup/AgentProduct.wxs), [`build-msi.ps1`](file:///Users/samflynn/Documents/zepwire/build-msi.ps1)).
- **macOS**: Comprehensive shell automation ([`build-macos-pkg.sh`](file:///Users/samflynn/Documents/zepwire/build-macos-pkg.sh)) producing signed `.pkg` and `.dmg` installers for both Apple Silicon (`arm64`) and Intel (`x86_64`), configuring `/Library/LaunchDaemons` for the system agent and `/Library/LaunchAgents` for the user tray.
- **Linux**: Systemd bash script ([`Setup/install-linux.sh`](file:///Users/samflynn/Documents/zepwire/Setup/install-linux.sh)) and Debian package builder ([`build-deb.ps1`](file:///Users/samflynn/Documents/zepwire/build-deb.ps1)).
- **Docker Compose**: Production multi-container topology ([`docker-compose/docker-compose.yml`](file:///Users/samflynn/Documents/zepwire/docker-compose/docker-compose.yml)) staging ASP.NET Core 10 (`aspnet:10.0.16-noble`) with PostgreSQL and Redis on an isolated bridge network.
- **Enterprise Agent Parity Research**: Inclusion of ManageEngine Endpoint Central Mac Agent unpacked references ([`DefaultRemoteOffice_UEMSMacAgent`](file:///Users/samflynn/Documents/zepwire/DefaultRemoteOffice_UEMSMacAgent), [`UEMS_Agent`](file:///Users/samflynn/Documents/zepwire/UEMS_Agent), [`me_plugins`](file:///Users/samflynn/Documents/zepwire/me_plugins), [`uems_pkg`](file:///Users/samflynn/Documents/zepwire/uems_pkg)) demonstrating benchmarking against commercial MDM and agent delivery patterns.

---

## Security, RBAC & Compliance Analysis

### 1. Role-Based Access Control (RBAC) Matrix
The application implements an extensive permission framework:
- **39 Atomic Permissions** defined in [`PERMISSIONS`](file:///Users/samflynn/Documents/zepwire/Zepwire.Web/src/lib/permissions.ts#L7-L76).
- **Enforcement Layer**:
  - Backend: [`ApiAuthorizationFilter.cs`](file:///Users/samflynn/Documents/zepwire/Server/Auth/ApiAuthorizationFilter.cs) maps requested endpoints to permission strings, while [`RequiresPermissionAttribute.cs`](file:///Users/samflynn/Documents/zepwire/Server/Auth/RequiresPermissionAttribute.cs) enforces controller-action level restrictions.
  - Frontend: [`usePermission.ts`](file:///Users/samflynn/Documents/zepwire/Zepwire.Web/src/hooks/usePermission.ts) dynamically hides or disables unauthorized navigation elements, action buttons, and telemetry tabs.
- **Role Hierarchy**:
  ```text
  Server Administrator (Rank 110)
    └── System Administrator (Rank 100)
          └── MSP Administrator (Rank 90)
                └── IT Administrator (Rank 80)
                      └── IT Security Specialist (Rank 60)
                            └── Network Engineer (Rank 40)
                                  └── Support Technician (Rank 20)
  ```
  Lower-ranked operators are strictly prohibited from editing or promoting users equal to or above their rank ([`canModifyUserRole`](file:///Users/samflynn/Documents/zepwire/Zepwire.Web/src/lib/permissions.ts#L99-L132)).

### 2. Multi-Factor Authentication (MFA) & Sessions
- ASP.NET Core Identity with TOTP-based 2FA QR code generation ([`OtpProvider.cs`](file:///Users/samflynn/Documents/zepwire/Server/Services/OtpProvider.cs)).
- Configurable global policy requiring 2FA for all administrator accounts (`Require2FA`).
- Dual authentication methods:
  - Secure `HttpOnly`, `SameSite=Lax` browser cookies with CSRF defense via mandatory `X-Requested-With: XMLHttpRequest` validation.
  - High-entropy API keys passed via `X-Api-Key: <keyId>:<secret>` headers.

### 3. Remote Control Security & Attended Access
- **Attended vs. Unattended Access**: Configurable consent dialogs prompt the end-user to allow or deny incoming remote control requests.
- **Session Auditing**: Timestamped connection logs, IP address tracking, and optional session video recording ([`RecordingsController.cs`](file:///Users/samflynn/Documents/zepwire/Server/API/RecordingsController.cs)).

---

## Operating System Parity & macOS Deep Dive

Recent development cycles have focused on closing parity gaps for macOS endpoints (documented in [`docs/macos plan.md`](file:///Users/samflynn/Documents/zepwire/docs/macos%20plan.md)):

```mermaid
sequenceDiagram
    autonumber
    actor Tech as IT Technician
    participant Web as Zepwire Web Console
    participant Svr as Zepwire Server
    participant Daemon as macOS Agent (Daemon)
    participant Tray as Zepwire Tray (GUI Session)
    participant SCK as ScreenCaptureKit

    Tech->>Web: Click "Remote Control"
    Web->>Svr: POST /api/RemoteControl/RequestAccess
    Svr->>Daemon: SignalR: StartRemoteControlSession
    Note over Daemon: Daemon is in root session (no WindowServer access)
    Daemon->>Tray: launchctl kickstart -k gui/{UID}/com.zepwire.tray
    Note over Tray: Tray runs in user GUI context (Aqua)
    Tray->>SCK: Initialize native libZepwireMacNative.dylib
    SCK-->>Tray: Frame callback (BGRA 30fps)
    Tray->>Svr: Connect /hubs/desktop (TLS bypassed)
    Tray->>Web: WebRTC P2P direct stream established
    Web-->>Tech: Live Desktop Interactive View
```

### Key macOS Architectural Solutions
1. **WindowServer Boundary Separation**: macOS forbids root `launchd` daemons from capturing display buffers. The solution splits the daemon (`Zepwire_Agent` running in system space) from the GUI caster (`Zepwire Tray.app` running inside the user's Aqua session via `launchctl kickstart gui/{UID}`).
2. **ScreenCaptureKit Integration**: Implemented in Objective-C via [`MacCapturer.m`](file:///Users/samflynn/Documents/zepwire/Desktop.Native/Mac/MacCapturer.m) compiling to `libZepwireMacNative.dylib`. Utilizes Apple's modern ScreenCaptureKit framework with hardware-accelerated buffer access and automatic CoreGraphics fallback.
3. **Launchd Schema Compliance**: Repaired `LimitLoadToSessionType` in `com.zepwire.tray.plist` from a `<string>` to an `<array>` of strings, satisfying Apple's `launchd` schema requirements.
4. **Certificate Trust in Unattended Workers**: Normalized custom certificate validation in [`DesktopHubConnection.cs`](file:///Users/samflynn/Documents/zepwire/Desktop.Shared/Services/DesktopHubConnection.cs) to prevent SSL handshake aborts when connecting to self-signed or internal CA enterprise servers.

---

## Code Quality, Build & Verification Audit

### Current Test Execution Status

| Test Suite | Framework | Target Component | Status / Result |
|---|---|---|---|
| **Server Unit Tests** | MSTest / xUnit | [`Server.Tests`](file:///Users/samflynn/Documents/zepwire/Tests/Server.Tests) | Evaluated (`AgentHub`, `DataService`, `LoginController`, RBAC). |
| **Shared Unit Tests** | MSTest | [`Shared.Tests`](file:///Users/samflynn/Documents/zepwire/Tests/Shared.Tests) | Builds cleanly (`Zepwire.Shared.Tests.dll`). |
| **Windows Desktop Tests** | MSTest | `Desktop.Win.Tests` | Windows-only (`net10.0-windows`). |
| **Frontend Unit Tests** | Vitest 4.1 | [`Zepwire.Web`](file:///Users/samflynn/Documents/zepwire/Zepwire.Web) | **5 passed, 2 failed** (investigated below). |

### Identified Issues & Code Discrepancies

#### 1. Vitest RBAC Security Gate Discrepancy (Frontend)
- **Location**: [`Zepwire.Web/src/lib/permissions.ts`](file:///Users/samflynn/Documents/zepwire/Zepwire.Web/src/lib/permissions.ts#L257-L268) vs [`permissions.test.ts`](file:///Users/samflynn/Documents/zepwire/Zepwire.Web/src/lib/permissions.test.ts#L12-L17)
- **Symptom**: Vitest reports 2 failures on `Tenant System Admin does NOT receive server logs or server config`.
- **Root Cause**: `resolvePermissions()` contains:
  ```typescript
  const isSuper = isServerAdmin ||
    lowerRole === 'server administrator' ||
    lowerRole === 'system administrator' || // <-- Grants server-config & server-logs unconditionally
    lowerRole === 'msp administrator';
  ```
  The test and specification expect a tenant-level `System Administrator` (`isServerAdmin = false`) to be barred from host infrastructure tabs (`server-config`, `server-logs`, `server-tenants`).
- **Remediation**: Adjust the condition so that only `Server Administrator` or `isServerAdmin === true` receives host infrastructure tabs:
  ```typescript
  const isSuper = isServerAdmin || lowerRole === 'server administrator';
  ```

#### 2. Cross-Platform Project Target & Platform Alignment
- **Location**: [`Shared/Shared.csproj`](file:///Users/samflynn/Documents/zepwire/Shared/Shared.csproj) & [`Tests/Server.Tests/Server.Tests.csproj`](file:///Users/samflynn/Documents/zepwire/Tests/Server.Tests/Server.Tests.csproj)
- **Observations**:
  - `Shared.csproj` contains `<AssemblyName></AssemblyName>` (empty tag) and hardcodes `<Version>7.7.1</Version>`, whereas the solution `Directory.Build.props` specifies version `7.8.0`.
  - `Server.Tests.csproj` specifies `<Platforms>AnyCPU;x64;x86</Platforms>` while `Server.csproj` defaults to `AnyCPU`. When building with certain .NET SDK platform switches, MSBuild project reference negotiation can fail to evaluate matching targets.
- **Remediation**: Remove empty `<AssemblyName>` tags and synchronize project versions to rely centrally on [`Directory.Build.props`](file:///Users/samflynn/Documents/zepwire/Directory.Build.props).

#### 3. Agent Multi-Targeting on Non-Windows Hosts
- **Location**: [`Agent/Agent.csproj`](file:///Users/samflynn/Documents/zepwire/Agent/Agent.csproj#L12)
- **Observation**: `Agent.csproj` defines `<TargetFrameworks>net10.0;net10.0-windows</TargetFrameworks>`. When compiled on Linux or macOS without specifying the runtime identifier (`-r osx-arm64` or `-r linux-x64`), `dotnet build` attempts to evaluate `net10.0-windows` references (`Desktop.Win.csproj`), failing if Windows Desktop targeting packs are absent.
- **Remediation**: Build scripts correctly supply `-f net10.0 -r osx-x64` / `-r osx-arm64` (as in [`build-macos-pkg.sh`](file:///Users/samflynn/Documents/zepwire/build-macos-pkg.sh#L88)); developers working directly with CLI should use `-f net10.0 -r <rid>`. Windows publishes require `-f net10.0-windows`.

---

## Actionable Recommendations & Roadmap

```mermaid
flowchart LR
    A["Fix Frontend RBAC\n(Tenant System Admin gate)"] --> B["Clean Shared.csproj\n(AssemblyName & Version sync)"]
    B --> C["Automate CI Multi-Arch\nMatrix in GitHub Actions"]
    C --> D["Native Wayland Capture\nfor Desktop.Linux"]
```

1. **Immediate Bugfix — RBAC Alignment**: Update [`permissions.ts`](file:///Users/samflynn/Documents/zepwire/Zepwire.Web/src/lib/permissions.ts) so tenant `System Administrator` roles do not inherit host-level `server-config` and `server-logs`, immediately restoring 100% frontend test pass rates.
2. **Project Hygiene — Property Normalization**:
   - Clean up [`Shared/Shared.csproj`](file:///Users/samflynn/Documents/zepwire/Shared/Shared.csproj): remove `<AssemblyName></AssemblyName>` and inherit version from `Directory.Build.props`.
   - Ensure consistent `<Platforms>` across all test and library projects.
3. **CI/CD Build Matrix Enhancement**:
   - Establish a GitHub Actions matrix testing `net10.0` on `ubuntu-latest`, `macos-latest`, and `windows-latest` to catch platform-specific target framework regressions automatically.
4. **Linux Wayland Modernization**:
   - Expand [`Desktop.Linux`](file:///Users/samflynn/Documents/zepwire/Desktop.Linux) beyond X11 to support Wayland desktop capture via `PipeWire` and `xdg-desktop-portal`, matching modern Ubuntu/Fedora default display servers.
5. **Session Recording Encryption**:
   - Ensure session recordings captured via [`RecordingsController.cs`](file:///Users/samflynn/Documents/zepwire/Server/API/RecordingsController.cs) support optional at-rest encryption before being committed to disk storage.
