# Agent Architecture

The Zepwire Agent is a cross-platform daemon and user interface installed on remote endpoints. It is responsible for handling connections from the Zepwire Server, reporting telemetry, capturing screen data, and executing remote commands.

## Codebase Layout

The agent codebase is highly modular, separating shared business logic from OS-specific APIs and user interfaces.

- **`Desktop.Shared`**: Contains the core logic that is agnostic to the operating system. This includes the WebRTC signaling logic, SignalR client connections, WebSockets, file transfer protocols, and the main state machine for remote control sessions.
- **`Desktop.UI`**: A cross-platform graphical user interface built using **Avalonia UI** (`App.axaml`). It provides the visual components for the agent, such as the Chat Window, Prompt for Access Window, File Transfer notifications, and the Session Indicator.
- **`Desktop.Native`**: Contains native interoperability wrappers (P/Invoke) for lower-level operating system APIs (e.g., interacting with User32 on Windows or X11 on Linux).
- **`Agent`**: The background service/daemon that runs with elevated privileges to ensure the agent remains persistent across reboots and user logoffs.
- **`Updater`**: A dedicated executable responsible for safely downloading and applying agent updates without breaking the connection chain.

## OS-Specific Implementations

To provide seamless remote control, input simulation, and screen capture on different operating systems, Zepwire implements OS-specific projects:

### 1. Windows (`Desktop.Win`)
- **Screen Capture**: Utilizes Windows Desktop Duplication (DXGI) or BitBlt for high-performance frame capture.
- **Input Simulation**: Uses `SendInput` APIs to inject keyboard and mouse events natively.
- **Service Management**: Integrates with the Windows Service Control Manager (SCM) to run the `Agent` as a SYSTEM service.
- **Build System**: Compiled and packaged into an `.msi` installer using WiX Toolset (`build-msi.ps1`).

### 2. macOS (`Desktop.Mac`)
- **Screen Capture**: Utilizes macOS specific frameworks (CoreGraphics / ScreenCaptureKit). Requires strict handling of macOS Screen Recording permissions (TCC).
- **Input Simulation**: Uses CoreGraphics Event Taps (`CGEventCreateMouseEvent`, `CGEventPost`) to simulate user input, requiring Accessibility permissions.
- **Service Management**: Integrates with `launchd` via `plist` files to run as a background daemon.
- **Build System**: Packaged into `.pkg` and `.app` bundles using native shell scripts (`build-macos-desktop.sh`, `build-macos-pkg.sh`).

### 3. Linux (`Desktop.Linux`)
- **Screen Capture**: Implements both X11 (via XShm / XDamage) and Wayland (via PipeWire / WebRTC wrappers) screen capture methods.
- **Input Simulation**: Uses `XTest` for X11 sessions and `uinput` or `evdev` for Wayland.
- **Service Management**: Integrates with `systemd` to run as a persistent service.
- **Build System**: Packaged into `.deb` files using PowerShell scripts (`build-deb.ps1`).

## Connection Flow

1. The `Agent` service starts and reads `ConnectionInfo.json`.
2. It establishes a persistent SignalR connection (HTTPS/WSS) to the Zepwire Server.
3. Upon a remote control request, the server passes WebRTC SDP offers to the agent over SignalR.
4. The agent's `Desktop.Shared` logic negotiates a direct P2P connection (or uses a TURN server).
5. Screen capture and input simulation are offloaded to the respective OS-specific implementations.

