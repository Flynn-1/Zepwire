# Zepwire Architecture & Project Layout

Zepwire is architected as a standard Client-Server application with an N-Tier design. The repository is organized as a unified monorepo containing the Backend (C# .NET), the Web Frontend (React/Vite), and the Desktop Agents (C# .NET).

## Directory Layout

```text
zepwire/
├── Agent/                 # Core Agent daemon/service logic
├── Desktop.Shared/        # Shared cross-platform agent logic (WebRTC, connections)
├── Desktop.UI/            # Avalonia-based UI for the desktop agent (Chat, Prompts)
├── Desktop.Native/        # P/Invoke and native interoperability functions
├── Desktop.Win/           # Windows-specific agent implementations (Input, Capture)
├── Desktop.Mac/           # macOS-specific agent implementations
├── Desktop.Linux/         # Linux-specific agent implementations
├── Server/                # ASP.NET Core Backend (API, SignalR, Entity Framework)
├── Setup/                 # WiX Toolset installer definitions for Windows
├── Shared/                # Data models, DTOs, and enums shared between Server & Agent
├── Tests/                 # Unit and Integration test projects
├── Updater/               # Standalone binary for updating the Agent in-place
├── Utilities/             # Various helper scripts and tooling
├── Zepwire.Web/           # React / Vite Web Frontend source code
├── docker-compose/        # Docker deployment configuration for Server
└── build-*/               # CI/CD and local build scripts for various OS packages
```

## System Architecture

1. **Frontend (Zepwire.Web)**:
   - A Single Page Application (SPA) built with React, Vite, and TypeScript.
   - Communicates with the `Server` via REST APIs (for data retrieval) and SignalR (for real-time device status updates).
   
2. **Backend (Server)**:
   - Built on ASP.NET Core.
   - Exposes RESTful API endpoints via `Controllers/` for Web UI interaction and script management.
   - Manages a persistent database (e.g., PostgreSQL, SQL Server, or SQLite) via Entity Framework Core.
   - Acts as the Signaling Server (WebRTC) and Connection Broker for all deployed Agents.
   
3. **Desktop Agent**:
   - Split into a background daemon (`Agent`) and user-session interfaces (`Desktop.UI`).
   - Initiates outbound persistent connections to the `Server` (avoiding NAT traversal issues).
   - Utilizes `Desktop.Shared` for cross-platform network communication, and OS-specific modules (`Desktop.Win`, `Desktop.Mac`, `Desktop.Linux`) for hardware interaction.

4. **Shared Data (`Shared`)**:
   - Ensures DTO (Data Transfer Object) consistency between the ASP.NET Core `Server` and the C# `Agent` implementations. This prevents serialization mismatches during SignalR messaging.

