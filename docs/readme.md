# Zepwire

Zepwire is a comprehensive, open-source Remote Monitoring and Management (RMM) and remote desktop control solution. Built with modern web and cross-platform technologies, Zepwire enables IT professionals, MSPs (Managed Service Providers), and system administrators to remotely manage, monitor, and troubleshoot fleets of devices across Windows, macOS, and Linux.

## Core Components

- **Zepwire Server**: An ASP.NET Core backend that serves as the central hub for signaling, API endpoints, agent management, and WebUI hosting. It uses SignalR for real-time communication and WebRTC for low-latency peer-to-peer screen sharing and remote control.
- **Zepwire Web UI**: A React/Vite-based frontend that provides a comprehensive dashboard for technicians to interact with devices, manage users, execute scripts, and view hardware/software inventories.
- **Zepwire Agents**: Cross-platform desktop clients installed on endpoints. They handle remote input, screen capture, file transfers, terminal access, and telemetry reporting.

## Project Structure

Zepwire is designed with modularity in mind. It separates OS-specific implementations from shared business logic, ensuring maximum code reuse while maintaining native capabilities on each supported platform. 

For more details on the architecture, see [Architecture](architecture.md).

## Quick Start

### Building from Source

Zepwire includes build scripts for all supported platforms:
- **Windows**: `build-msi.ps1`, `build-all.ps1`
- **macOS**: `build-macos-desktop.sh`, `build-macos-pkg.sh`
- **Linux**: `build-deb.ps1`

### Running via Docker
A `docker-compose.yml` file is provided to quickly spin up the Zepwire Server environment along with any required database or caching services.

```bash
cd docker-compose
docker-compose up -d
```

## Documentation Index

- [Architecture Overview](architecture.md)
- [Security Model](security.md)
- [Role-Based Access Control (RBAC)](RBAC.md)
- [Agent Architecture](Agents.md)
- [Web UI Design & Tabs](design.md)
- [Core Features](features.md)
- [Functions & API Reference](functions.md)

## License

Zepwire is distributed under its respective open-source license. Please refer to the `LICENSE` file for more details.

