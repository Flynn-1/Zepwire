# Zepwire Web UI Design

The Zepwire Web Dashboard (`Zepwire.Web`) is the primary interface for technicians and administrators. It is a React 19 / Vite / TypeScript SPA (Tailwind CSS v4, hash routing) organized into several functional views (tabs) that cater to distinct administrative needs.

## Global Views

### 1. Dashboard (`DashboardView`)
The landing page upon logging in. Provides a high-level overview of the organization's health, including active alerts, online/offline device counts, recent audit logs, and quick actions.

### 2. Inventory / Devices (`InventoryView`)
A comprehensive list of all enrolled endpoints.
- **Behavior**: Displays sortable and filterable grids showing device name, OS, IP address, and online status. Technicians can click on a specific device to access device-specific tabs (Remote Control, File Manager, etc.).
- **Recordings**: The recordings modal lists session recordings with a format badge — playable v2/plain recordings show Play/Download; legacy-format recordings show a disabled **Legacy** badge and cannot be played (the v1 decryption path was removed).

### 3. Device Groups (`DeviceGroupsView`)
Allows administrators to logically group devices (e.g., by location, department, or client).
- **Behavior**: Enables assigning specific RBAC policies to groups, ensuring technicians only see devices they are authorized to manage.

### 4. Deploy (`DeployView`)
Provides instructions and generated scripts/installers to enroll new devices into the Zepwire server.
- **Behavior**: Generates time-sensitive or static deployment tokens and PowerShell/Bash scripts to run on target endpoints. Agents are self-contained — no .NET runtime install is required on the endpoint.

### 5. Scripts (`ScriptsView`)
A repository for maintaining PowerShell, Bash, or Batch scripts.
- **Behavior**: Users can write, save, and categorize scripts. Scripts can be executed ad-hoc on selected devices or scheduled.

### 6. Users (`UserManagementView`)
Manages the Team Members (technicians) within the Organization.
- **Behavior**: Allows inviting new users, resetting 2FA, and assigning them to specific Device Groups or Roles.

### 7. Confirm Email (`ConfirmEmailView`)
Landing page for email confirmation links (`/confirm-email?email=...&token=...`).
- **Behavior**: Reads the query parameters and calls `POST /api/Login/ConfirmEmail`; shows success/failure state. A "resend confirmation email" action is available for unconfirmed accounts (the API always returns the same generic response to prevent account enumeration).

## Device-Specific Tabs

When a technician selects a specific device from the Inventory, they are presented with device-specific management tabs:

### 1. Remote Control (`RemoteControlView`)
- **Behavior**: Initiates a WebRTC connection to the endpoint. Displays the remote screen and captures local keyboard/mouse input to send to the remote machine. Includes a toolbar for sending special keystrokes (Ctrl+Alt+Del), blanking the remote screen, or toggling multiple monitors.

### 2. File Manager (`FileManagerView`)
- **Behavior**: Opens a dual-pane interface (local vs. remote) allowing technicians to browse the remote file system, upload/download files, create directories, and delete files without interrupting the end-user.

### 3. Task Manager (`TaskManagerPanel`)
- **Behavior**: Displays a live list of running processes on the remote machine. Technicians can kill processes, view CPU/Memory usage, and identify bottlenecks.

### 4. Terminal (`InteractiveTerminal`)
- **Behavior**: Opens a hidden, interactive command-line interface (PowerShell on Windows, Bash on Linux/Mac) running under the context of the Agent service.

### 5. Event Viewer (`EventViewerPanel`)
- **Behavior**: Fetches and filters OS-level event logs (Windows Event Logs or Syslog) to help troubleshoot crashes or errors.

### 6. Registry (`RegistryPanel`)
- **Behavior**: (Windows Only) Provides a UI to navigate, add, edit, and delete Windows Registry keys and values.

### 7. Hardware Health & Details (`HardwareHealthPanel` / `HardwareDetailsView`)
- **Behavior**: Displays deep telemetry including CPU temperatures, SMART disk status, RAM configuration, and BIOS information.

### 8. Patch Management (`PatchManagementView`)
- **Behavior**: Allows scanning for missing OS updates and remotely triggering installations.

## Administrative Tabs

### 1. Organization Settings (`OrganizationView` / `SettingsView`)
- **Behavior**: Configures org-wide defaults, security policies (e.g., forcing 2FA), and integration settings. Branding and API Keys are embedded as sub-tabs scoped to the active organization.

### 2. Branding (`BrandingView`)
- **Behavior**: Allows MSPs to upload custom logos, change UI colors, and customize the text on the Agent's Self-Service portal to match their company identity.

### 3. API Keys & Webhooks (`ApiKeysView` / `WebhooksView`)
- **Behavior**: Generates API keys for external integrations and configures HTTP Webhooks to fire on specific events (e.g., device offline, script failed).

### 4. Audit Logs (`AuditLogsView`)
- **Behavior**: A read-only ledger of all actions performed by users (e.g., "User X initiated Remote Control on Device Y"). Essential for compliance.

### 5. Server Configuration (`ServerConfigView` / `ServerTenantsView`)
- **Behavior**: (Server Admins Only) Manages global server settings, SMTP email configuration, multi-tenancy, and reverse proxy setup.

## Design System

- Semantic theme tokens (`src/lib/theme.ts`, 24 runtime presets) mapped in `src/index.css` via Tailwind v4 `@theme` to CSS custom properties; dark/light modes persist to `localStorage`.
- Shared UI primitives in `src/components/ui/` (`Button`, `Badge`, `Input`, `Modal`, `Drawer`, `Card`) with standardized radii and spacing.
- Enterprise typography (Inter, JetBrains Mono), WCAG AA contrast targets, no neon/glassmorphism effects.
