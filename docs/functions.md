# Zepwire Functions & API Reference

Zepwire's functionality is exposed through a series of REST API Controllers on the backend (`Server`) and implemented by services within the `Agent`. Due to the sheer scale of the codebase, this document details the primary functional controllers and the core methods they expose, providing an in-depth look at how the system operates.

## Server API Controllers

### `RemoteControlController`
Handles the lifecycle of WebRTC remote control sessions.
- **`GetIceServers()`**: Returns the configured STUN/TURN servers required for WebRTC NAT traversal.
- **`InitiateSession(deviceId)`**: Signals the target device via SignalR that a technician wishes to connect. Returns the initial SDP offer/answer framework.

### `FileManagerController`
Provides the HTTP endpoints for the Remote File Manager feature.
- **`GetDrives(deviceId)`**: Requests the agent to enumerate available storage drives.
- **`GetFiles(deviceId, path)`**: Lists the contents of a specific directory on the remote machine.
- **`UploadFile(deviceId, path, file)`**: Streams a file upload to the target path via the SignalR/WebRTC data channel.
- **`DownloadFile(deviceId, path)`**: Requests a file from the agent and streams it to the technician's browser.
- **`DeleteFile(deviceId, path)`**: Instructs the agent to delete a file or directory.

### `ScriptingController` & `ScriptsApiController`
Manages the storage and execution of automation scripts.
- **`SaveScript(scriptDto)`**: Validates and stores a new PowerShell/Bash script in the database.
- **`RunScript(deviceId, scriptId)`**: Queues a script for execution. The server pushes the script payload to the agent via SignalR.
- **`GetScriptResults(jobId)`**: Polls or retrieves the STDOUT/STDERR logs returned by the agent after execution.

### `ScheduledTasksController`
- **`CreateTask(cron, scriptId, deviceGroupId)`**: Creates a recurring CRON job that will execute a specific script against a group of devices.
- **`CancelTask(taskId)`**: Halts a scheduled task.

### `EventLogsController`
- **`GetEventLogs(deviceId, logName, limit)`**: Instructs the agent to query the OS Event Viewer (or syslog) and return a paginated list of system events.

### `HardwareHealthController`
- **`GetTelemetry(deviceId)`**: Fetches the latest hardware sensor data (CPU Temp, RAM usage, Fan speeds) stored in the database. The agent pushes this data periodically via background telemetry threads.

### `RegistryController` (Windows Only)
- **`GetRegistryKeys(deviceId, hive, path)`**: Enumerates the Windows Registry at the specified path.
- **`SetRegistryValue(...)`**: Modifies or creates a registry key remotely.

### `OrganizationManagementController` & `TeamMembersController`
- **`InviteUser(email, role)`**: Generates an invitation link and emails it to a new technician.
- **`AssignDeviceGroup(userId, groupId)`**: Updates the RBAC mapping in the database to grant a technician access to a specific group of endpoints.

## Agent Core Functions (Desktop.Shared & Desktop.Native)

While the Server routes commands, the Agent executes them. Core functional components include:

### `RemoteControlService`
- **`StartScreenCapture()`**: Invokes the OS-specific screen capture pipeline (DXGI, CoreGraphics, or X11) and begins feeding frames to the WebRTC video track.
- **`HandleInput(inputEvent)`**: Parses incoming keyboard and mouse events from the WebRTC Data Channel and passes them to the OS native input simulator.

### `FileTransferService`
- **`ProcessUploadChunk(chunk)`**: Reconstructs binary files sent over the network and writes them to the local disk.

### `TelemetryService`
- **`GatherSpecs()`**: Runs OS-specific commands (like WMI queries on Windows, or parsing `/proc` on Linux) to build the hardware inventory profile, which is then serialized and posted to the Server.
