# Explorer 2 Context: Finding 5 (Multi-Tenant IDOR)
Target:
Finding 5: Multi-Tenant IDOR across all 10 device management controllers:
- Server/API/SecurityAuditController.cs
- Server/API/FileManagerController.cs
- Server/API/ProcessesController.cs
- Server/API/ServicesController.cs
- Server/API/RegistryController.cs
- Server/API/ScheduledTasksController.cs
- Server/API/SoftwareController.cs
- Server/API/EventLogsController.cs
- Server/API/HardwareHealthController.cs
- Server/API/NetworkDiagController.cs
Compare with Server/API/ScriptingController.cs and check data service methods (DoesUserHaveAccessToDevice, GetUserByName, etc.) and authorization filters.
