using Zepwire.Shared.Enums;

namespace Zepwire.Shared.Interfaces;
public interface IAgentHubClient
{
    Task ChangeWindowsSession(
        string viewerConnectionId,
        string sessionId,
        string accessKey,
        string userConnectionId,
        string requesterName,
        string orgName,
        string orgId,
        int targetSessionId);

    Task SendChatMessage(
        string senderName, 
        string message, 
        string orgName, 
        string orgId, 
        bool disconnected, 
        string senderConnectionId);

    Task InvokeCtrlAltDel();

    Task DeleteLogs();

    Task ExecuteCommand(
        ScriptingShell shell, 
        string command, 
        string authToken, 
        string senderUsername, 
        string senderConnectionId,
        bool runAsSystem);

    Task ExecuteCommandFromApi(ScriptingShell shell,
            string authToken,
            string requestID,
            string command,
            string senderUsername);

    Task GetLogs(string senderConnectionId);

    Task GetPowerShellCompletions(
        string inputText, 
        int currentIndex, 
        CompletionIntent intent, 
        bool? forward, 
        string senderConnectionId);

    Task ReinstallAgent();

    Task UninstallAgent();

    Task RemoteControl(
        Guid sessionId, 
        string accessKey, 
        string userConnectionId, 
        string requesterName, 
        string orgName, 
        string orgId);

    Task RestartScreenCaster(
        string[] viewerIds, 
        string sessionId, 
        string accessKey, 
        string userConnectionId, 
        string requesterName, 
        string orgName, 
        string orgId);

    Task RunScript(
        Guid savedScriptId, 
        int scriptRunId, 
        string initiator, 
        ScriptInputType scriptInputType, 
        string authToken,
        bool runAsSystem,
        string senderConnectionId);

    Task TransferFileFromBrowserToAgent(
        string transferId, 
        string[] fileIds, 
        string requesterId, 
        string expiringToken,
        string targetDirectory);

    Task TriggerHeartbeat();

    Task WakeDevice(string macAddress);

    Task InstallSelfServiceApp(string name, string downloadUrl, string? expectedHash = null);
    Task UninstallSelfServiceApp(string appName, string uninstallPath, string arguments);
    Task RunWingetUpgrade(string adminConnectionId);
    Task RunSinglePatchUpgrade(string adminConnectionId, string patchId, string patchType);
    
    Task StartInteractiveTerminal(string sessionId, string shellMode, string viewerConnectionId);
    Task SendTerminalInput(string sessionId, string base64Data);
    Task ResizeTerminal(string sessionId, int cols, int rows);
    Task StopInteractiveTerminal(string sessionId);
    Task GetServices(string requestId);
    Task ControlService(string requestId, string serviceName, string action, string? startupType);

    Task GetDirectoryContents(string requestId, string targetPath);
    Task DeleteRemoteItem(string requestId, string targetPath);
    Task DownloadFileChunk(string requestId, string targetPath);
    Task RenameRemoteItem(string requestId, string targetPath, string newName);
    Task MoveRemoteItem(string requestId, string sourcePath, string destPath);
    Task CopyRemoteItem(string requestId, string sourcePath, string destPath);
    Task CreateRemoteDirectory(string requestId, string targetPath);
    Task CreateRemoteFile(string requestId, string targetPath);

    Task GetSoftwareList(string requestId);
    Task UninstallSoftware(string requestId, string name, string? uninstallString);

    Task GetProcesses(string requestId);
    Task KillProcess(string requestId, int processId, string? processName);

    Task GetRegistryKey(string requestId, string keyPath);
    Task CreateRegistryKey(string requestId, string parentPath, string keyName);
    Task DeleteRegistryKey(string requestId, string keyPath);
    Task SetRegistryValue(string requestId, string keyPath, string valueName, string valueType, string valueData);
    Task DeleteRegistryValue(string requestId, string keyPath, string valueName);

    Task GetEventLogs(string requestId, string logChannel, string? levelFilter, int maxRecords, string? searchQuery);
    Task ClearEventLog(string requestId, string logChannel);

    Task GetScheduledTasks(string requestId, string? folderPath);
    Task RunScheduledTask(string requestId, string taskPath);
    Task SetScheduledTaskState(string requestId, string taskPath, bool enable);
    Task DeleteScheduledTask(string requestId, string taskPath);
    Task CreateScheduledTask(string requestId, string taskName, string actionPath, string? arguments, string triggerType, string? startTime, bool runAsSystem);

    Task GetHardwareHealth(string requestId);

    Task GetSecurityPosture(string requestId);
    Task GetBitLockerRecoveryKey(string requestId, string driveLetter);

    Task GetNetworkDiagnostics(string requestId);
    Task FlushDnsCache(string requestId);
    Task RunPing(string requestId, string targetHost, int count);
    Task RunTraceroute(string requestId, string targetHost);

    Task LaunchInteractiveTool(string toolName, bool asSystem = false);
    Task RebootDevice();
    Task BrandingUpdated();
}

