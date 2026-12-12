# Zepwire Architecture & Project Layout

Zepwire is a commercial SaaS RMM platform (with an on-premise deployment option) architected as a client-server application. The repository is a unified monorepo containing the backend (ASP.NET Core, .NET 10), the web frontend (React/Vite), and the cross-platform agents (C#/.NET 10).

## Directory Layout

```text
zepwire/
├── Agent/                 # Core Agent daemon/service logic (self-contained publish)
├── Desktop.Shared/        # Shared cross-platform agent logic (WebRTC, connections)
├── Desktop.UI/            # Avalonia-based UI for the desktop agent (Chat, Prompts)
├── Desktop.Native/        # P/Invoke and native interoperability functions
├── Desktop.Win/           # Windows-specific agent implementations (Direct3D 11 capture, Input)
├── Desktop.Mac/           # macOS-specific agent implementations
├── Desktop.Linux/         # Linux-specific agent implementations
├── Server/                # ASP.NET Core Backend (API, SignalR hubs, Entity Framework)
├── Setup/                 # WiX Toolset installer for Windows (embeds self-contained Agent payload)
├── Shared/                # Data models, DTOs, and enums shared between Server & Agent
├── Tests/                 # Server.Tests (231), Shared.Tests (8), E2E.Tests (51), LoadTester
├── Updater/               # Standalone binary for updating the Agent in-place
├── Utilities/             # Various helper scripts and tooling
├── Zepwire.Web/           # React 19 / Vite Web Frontend source code
├── docker-compose/        # Docker deployment configuration for Server
└── build-*/               # Build scripts for various OS packages
```

## System Architecture

1. **Frontend (Zepwire.Web)**:
   - A Single Page Application (SPA) built with React 19, Vite, and TypeScript.
   - Communicates with the `Server` via REST APIs (for data retrieval) and SignalR (for real-time device status updates).

2. **Backend (Server)**:
   - Built on ASP.NET Core (.NET 10).
   - Exposes RESTful API endpoints via `API/` controllers for Web UI interaction and script management.
   - Manages a persistent database (PostgreSQL, SQL Server, or SQLite) via Entity Framework Core 10.
   - Acts as the signaling server (WebRTC) and connection broker for all deployed agents.
   - SignalR hubs: `/hubs/desktop` (DesktopHub), `/hubs/viewer` (ViewerHub, cookie-authenticated technicians), `/hubs/service` (AgentHub).
   - **Tenant isolation**: EF Core query filters scope 22 entities by organization. `TenantContextMiddleware` resolves the caller's tenant after authentication (fail-closed for authenticated users); `ViewerHub` resolves at connect and re-applies scope per invocation. Server/root admins are unrestricted by design; org admins are scoped to their home org or a validated child org.

3. **Desktop Agent**:
   - Split into a background daemon (`Agent`) and user-session interfaces (`Desktop.UI`).
   - Initiates outbound persistent connections to the `Server` (avoiding NAT traversal issues).
   - Utilizes `Desktop.Shared` for cross-platform network communication, and OS-specific modules (`Desktop.Win`, `Desktop.Mac`, `Desktop.Linux`) for hardware interaction.
   - Published **self-contained** (single-file, includes the .NET 10 runtime) — endpoints need no runtime installed. `Zepwire_Updater` is published alongside the Agent for in-place updates.

4. **Shared Data (`Shared`)**:
   - Ensures DTO consistency between the ASP.NET Core `Server` and the C# `Agent` implementations, preventing serialization mismatches during SignalR messaging.

## Deployment Models

- **Cloud (SaaS)**: Licensor-hosted, multi-tenant. One server instance hosts many organizations with data-layer isolation.
- **On-Premise**: Customer-hosted, single-tenant per installation, under a signed license key (edition, expiry, device/user caps). See `LICENSE` Schedule B.

## API Documentation

OpenAPI is served by the built-in `Microsoft.AspNetCore.OpenApi` generator at `/openapi` (admin-gated in production).
