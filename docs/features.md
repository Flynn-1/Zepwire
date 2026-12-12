# Zepwire Features

Zepwire offers a robust feature set tailored for remote IT administration, ensuring tasks can be completed securely, efficiently, and often silently without disrupting the end-user.

## 1. Remote Desktop Control
The flagship feature of Zepwire is its high-performance Remote Control capability.
- **WebRTC Base**: Unlike traditional RDP or VNC, Zepwire uses WebRTC to establish a direct, low-latency, encrypted Peer-to-Peer connection between the technician's browser and the agent.
- **Unattended & Attended Access**: Technicians can connect silently to servers, or configure the agent to prompt the end-user for permission before a session begins.
- **Multi-Monitor Support**: Seamlessly switch between multiple displays connected to the remote machine.
- **Clipboard Sync**: Copy and paste text and images between the local and remote machines.
- **Session Recordings**: Sessions can be recorded and encrypted at rest with AES-GCM (v2). Recordings are listed with a format classification; legacy v1 recordings are shown as non-playable (the v1 decryption path was removed for security).

## 2. Background Management (Silent Tools)
Many administrative tasks do not require seeing the user's screen. Zepwire provides a suite of tools that operate entirely in the background.
- **File Manager**: Browse, upload, and download files directly from the remote filesystem.
- **Interactive Terminal**: Spawn a hidden command prompt (PowerShell or Bash) running as the SYSTEM/root user.
- **Task Manager**: View and kill errant processes.
- **Registry Editor**: Modify the Windows Registry remotely.
- **Event Viewer**: Query and filter system logs to diagnose issues without interrupting the user.

## 3. Automation and Scripting
- **Script Repository**: Store custom scripts (PowerShell, CMD, Bash) centrally on the server.
- **Ad-Hoc Execution**: Run scripts on a single device or a massive batch of devices simultaneously.
- **Scheduled Tasks**: Schedule scripts to run at specific times or on a recurring basis.
- **Script Results**: View the standard output (STDOUT) and standard error (STDERR) returned by the scripts directly in the web dashboard.

## 4. Hardware and Software Inventory
- **Hardware Telemetry**: Zepwire automatically collects and updates hardware specs, including CPU model, RAM, Disk space, and Motherboard serial numbers.
- **Health Monitoring**: Tracks CPU temperatures, SMART disk health, and alerts technicians if a component is failing.
- **Software Inventory**: Lists all installed applications on the endpoint.

## 5. Security & Access Control
- **Role-Based Access Control (RBAC)**: Restrict technicians to specific Device Groups.
- **Multi-Tenant Isolation**: EF Core query filters scope data per organization; the technician hub (`ViewerHub`) applies tenant scope per invocation and fails closed for unresolvable users.
- **Multi-Factor Authentication (2FA)**: Mandate TOTP-based 2FA for all dashboard users, with single-use codes (replay protection).
- **Email Confirmation**: Accounts must confirm their email before sign-in; resend and admin-confirm flows are available without leaking account existence.
- **Audit Logging**: Every action (logins, file downloads, script executions) is permanently logged for compliance and security reviews.

## 6. Patch Management
- Scans Windows (and Linux/macOS where supported) endpoints for missing operating system updates.
- Technicians can approve and push patches remotely, or schedule them during maintenance windows.

## 7. Branding & White-Labeling
- Managed Service Providers (MSPs) can upload their own logo, icon, and custom color scheme.
- The installed Desktop Agent will display the MSP's branding, making it look like a proprietary internal IT tool rather than a third-party application.
- Custom text can be injected into the end-user Help/Self-Service windows.

## 8. Webhooks & API Integration
- Exposes RESTful API endpoints for every action available in the UI.
- Supports outgoing Webhooks, allowing Zepwire to notify external systems (like Slack, Microsoft Teams, or a ticketing system/PSA) when a device goes offline or a script fails.
- OpenAPI schema is served at `/openapi` (admin-gated in production).

## 9. Deployment Models
- **Cloud (SaaS)**: Licensor-hosted, multi-tenant — one instance serves many organizations with data-layer isolation.
- **On-Premise**: Customer-hosted under a signed license key (edition, expiry, device/user caps) with a 30-day offline grace period. See `LICENSE` Schedule B.
- **Self-contained agents**: Windows, macOS, and Linux agents publish with the .NET 10 runtime included — no runtime installation required on endpoints.
