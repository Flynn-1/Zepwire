using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.Extensions.Logging;
using Zepwire.Shared;
using Zepwire.Shared.Dtos;
using Zepwire.Shared.Entities;
using Zepwire.Shared.Enums;
using Zepwire.Shared.Utilities;
using System;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;
using System.Threading.Tasks;

namespace Zepwire.Agent.Services;

public interface IScriptExecutor
{
    Task RunCommandFromApi(ScriptingShell shell, string requestID, string command, string senderUsername, string authToken, HubConnection hubConnection);
    Task RunCommandFromTerminal(ScriptingShell shell, string command, string authToken, string senderUsername, string senderConnectionID, ScriptInputType scriptInputType, TimeSpan timeout, bool runAsSystem, HubConnection hubConnection);
    Task RunScript(Guid savedScriptId, int scriptRunId, string initiator, ScriptInputType scriptInputType, string authToken, bool runAsSystem, string senderConnectionId, HubConnection hubConnection);
}

public class ScriptExecutor : IScriptExecutor
{
    private readonly IConfigService _configService;
    private readonly IScriptingShellFactory _scriptingShellFactory;
    private readonly IHttpClientFactory _httpFactory;
    private readonly ILogger<ScriptExecutor> _logger;

    public ScriptExecutor(
        IConfigService configService, 
        IScriptingShellFactory scriptingShellFactory,
        IHttpClientFactory httpFactory,
        ILogger<ScriptExecutor> logger)
    {
        _configService = configService;
        _scriptingShellFactory = scriptingShellFactory;
        _httpFactory = httpFactory;
        _logger = logger;
    }


    public async Task RunCommandFromApi(ScriptingShell shell,
        string requestID,
        string command,
        string senderUsername,
        string authToken,
        HubConnection hubConnection)
    {
        try
        {

            var result = await ExecuteScriptContent(shell, requestID, command, TimeSpan.FromMinutes(AppConstants.ScriptRunExpirationMinutes), runAsSystem: true);

            result.InputType = ScriptInputType.Api;
            result.SenderUserName = senderUsername;
            result.DeviceID = _configService.GetConnectionInfo().DeviceID;

            _ = await SendResultsToApi(result, authToken);
            await hubConnection.SendAsync("ScriptResultViaApi", requestID);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error while running command from API.");
        }
    }

    public async Task RunCommandFromTerminal(ScriptingShell shell,
                string command,
                string authToken,
                string senderUsername,
                string senderConnectionID,
                ScriptInputType scriptInputType,
                TimeSpan timeout,
                bool runAsSystem,
                HubConnection hubConnection)
    {
        try
        {
            var result = await ExecuteScriptContent(shell, senderConnectionID, command, timeout, runAsSystem);

            result.InputType = scriptInputType;
            result.SenderUserName = senderUsername;
            result.SenderConnectionID = senderConnectionID;
            result.DeviceID = _configService.GetConnectionInfo().DeviceID;

            var responseResult = await SendResultsToApi(result, authToken);
            if (responseResult is null)
            {
                _logger.LogWarning("SendResultsToApi returned null response for terminal command '{command}'. Attempting direct SignalR fallback SubmitScriptResult.", command);
                try
                {
                    await hubConnection.SendAsync("SubmitScriptResult", result);
                    return;
                }
                catch (Exception hubEx)
                {
                    _logger.LogError(hubEx, "Direct SignalR fallback SubmitScriptResult also failed.");
                }

                // Route the error back to the viewer via the TerminalOutput hub method
                // so the React SPA can display it instead of silently timing out.
                await hubConnection.SendAsync("TerminalOutputForConnection",
                    senderConnectionID,
                    "ERROR: Failed to submit command result to server. Check agent connectivity and logs.",
                    "text-danger");
                return;
            }
            await hubConnection.SendAsync("ScriptResult", responseResult.Id);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error while running command from terminal.");
            // Route the error back via TerminalOutputForConnection so the React SPA viewer
            // receives a visible error message instead of a 30-second silent timeout.
            try
            {
                await hubConnection.SendAsync("TerminalOutputForConnection",
                    senderConnectionID,
                    $"ERROR: {ex.Message}",
                    "text-danger");
            }
            catch (Exception innerEx)
            {
                _logger.LogError(innerEx, "Failed to send terminal error to viewer for connection {connectionId}.", senderConnectionID);
            }
        }
    }

    public async Task RunScript(Guid savedScriptId,
                int scriptRunId,
                string initiator,
                ScriptInputType scriptInputType,
                string expiringToken,
                bool runAsSystem,
                string senderConnectionId,
                HubConnection hubConnection)
    {
        try
        {
            _logger.LogInformation(
                "Script run started.  Script ID: {savedScriptId}. Script Run: {scriptRunId}. Initiator: {initiator}.",
                savedScriptId,
                scriptRunId,
                initiator);

            var host = _configService.GetConnectionInfo().Host?.TrimEnd('/') ?? string.Empty;
            var url = $"{host}/api/SavedScripts/{savedScriptId}";
            using var handler = new HttpClientHandler
            {
#if DEBUG
                ServerCertificateCustomValidationCallback = HttpClientHandler.DangerousAcceptAnyServerCertificateValidator
#endif
            };
            using var hc = new HttpClient(handler);
            hc.DefaultRequestHeaders.Add(AppConstants.ExpiringTokenHeaderName, expiringToken);
            hc.DefaultRequestHeaders.Add("X-Requested-With", "XMLHttpRequest");
            var response = await hc.GetAsync(url);
            if (!response.IsSuccessStatusCode)
            {
                var errorMsg = $"[Error] Failed to get saved script (Status Code: {response.StatusCode}).";
                _logger.LogWarning(errorMsg);
                if (!string.IsNullOrWhiteSpace(senderConnectionId))
                {
                    try
                    {
                        await hubConnection.SendAsync("TerminalOutputForConnection",
                            senderConnectionId,
                            errorMsg,
                            "text-danger");
                    }
                    catch (Exception ex)
                    {
                        _logger.LogError(ex, "Failed to send terminal error to viewer.");
                    }
                }
                return;
            }

            var savedScript = await response.Content.ReadFromJsonAsync<SavedScript>();

            if (savedScript is null)
            {
                var errorMsg = "[Error] Failed to deserialize saved script.";
                _logger.LogWarning(errorMsg);
                if (!string.IsNullOrWhiteSpace(senderConnectionId))
                {
                    try
                    {
                        await hubConnection.SendAsync("TerminalOutputForConnection",
                            senderConnectionId,
                            errorMsg,
                            "text-danger");
                    }
                    catch (Exception ex)
                    {
                        _logger.LogError(ex, "Failed to send terminal error to viewer.");
                    }
                }
                return;
            }

            if (string.IsNullOrWhiteSpace(savedScript.Content))
            {
                var errorMsg = "[Warning] Script content is empty. Aborting script run.";
                _logger.LogWarning(errorMsg);
                if (!string.IsNullOrWhiteSpace(senderConnectionId))
                {
                    try
                    {
                        await hubConnection.SendAsync("TerminalOutputForConnection",
                            senderConnectionId,
                            errorMsg,
                            "text-warning");
                    }
                    catch (Exception ex)
                    {
                        _logger.LogError(ex, "Failed to send terminal error to viewer.");
                    }
                }
                return;
            }

            using (var sha256 = System.Security.Cryptography.SHA256.Create())
            {
                var hashBytes = sha256.ComputeHash(System.Text.Encoding.UTF8.GetBytes(savedScript.Content));
                var hashHex = Convert.ToHexString(hashBytes).ToLowerInvariant();
                _logger.LogInformation("Script execution payload hash SHA-256: {hashHex} for script {savedScriptId}", hashHex, savedScriptId);
            }

            var result = await ExecuteScriptContent(savedScript.Shell,
                Guid.NewGuid().ToString(),
                savedScript.Content,
                TimeSpan.FromMinutes(AppConstants.ScriptRunExpirationMinutes),
                runAsSystem);

            result.SenderUserName = initiator;
            result.ScriptRunId = scriptRunId;
            result.InputType = scriptInputType;
            result.SavedScriptId = savedScriptId;
            result.DeviceID = _configService.GetConnectionInfo().DeviceID;
            // Set the ViewerHub connection ID so the server can route output back to the browser
            result.SenderConnectionID = senderConnectionId;

            var responseResult = await SendResultsToApi(result, expiringToken);

            // Trigger AgentHub.ScriptResult so the server pushes output to the ViewerHub client and device group
            if (responseResult is not null)
            {
                await hubConnection.SendAsync("ScriptResult", responseResult.Id);
            }
            else
            {
                // Fallback: If HTTP POST failed, submit result directly over SignalR
                _logger.LogWarning("HTTP POST to /api/ScriptResults failed. Submitting result via SignalR SubmitScriptResult.");
                await hubConnection.SendAsync("SubmitScriptResult", result);
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error while running script.");
            if (!string.IsNullOrWhiteSpace(senderConnectionId))
            {
                try
                {
                    await hubConnection.SendAsync("TerminalOutputForConnection",
                        senderConnectionId,
                        $"[Error] Script execution failed: {ex.Message}",
                        "text-danger");
                }
                catch (Exception innerEx)
                {
                    _logger.LogError(innerEx, "Failed to send terminal error to viewer for connection {connectionId}.", senderConnectionId);
                }
            }
        }
    }

    private async Task<ScriptResultDto> ExecuteScriptContent(
        ScriptingShell shell,
        string terminalSessionId,
        string command,
        TimeSpan timeout,
        bool runAsSystem)
    {
        // Cross-platform shell translation:
        // If on Linux or macOS, CMD and WinPS must gracefully map to Bash
        if (!EnvironmentHelper.IsWindows && (shell == ScriptingShell.CMD || shell == ScriptingShell.WinPS))
        {
            _logger.LogInformation("Non-Windows OS detected: redirecting shell {shell} to Bash.", shell);
            shell = ScriptingShell.Bash;
        }
        else if (EnvironmentHelper.IsWindows && shell == ScriptingShell.Bash)
        {
            _logger.LogInformation("Windows OS detected: redirecting Bash to CMD.");
            shell = ScriptingShell.CMD;
        }

        switch (shell)
        {
            case ScriptingShell.PSCore:
                return await _scriptingShellFactory
                    .GetOrCreatePsCoreShell(terminalSessionId, runAsSystem)
                    .WriteInput(command);

            case ScriptingShell.WinPS:
                if (EnvironmentHelper.IsWindows)
                {
                    var instance = await _scriptingShellFactory
                      .GetOrCreateExternalShell(ScriptingShell.WinPS, terminalSessionId, runAsSystem);

                    return await instance.WriteInput(command, timeout);
                }
                break;

            case ScriptingShell.CMD:
                if (EnvironmentHelper.IsWindows)
                {
                    var instance = await _scriptingShellFactory
                         .GetOrCreateExternalShell(ScriptingShell.CMD, terminalSessionId, runAsSystem);

                    return await instance.WriteInput(command, timeout);
                }
                break;

            case ScriptingShell.Bash:
                {
                    var instance = await _scriptingShellFactory
                        .GetOrCreateExternalShell(ScriptingShell.Bash, terminalSessionId, runAsSystem);

                    return await instance.WriteInput(command, timeout);
                }
            default:
                break;
        }
        throw new InvalidOperationException($"Unknown shell type: {shell}");
    }
    private async Task<ScriptResultResponse?> SendResultsToApi(ScriptResultDto result, string expiringToken)
    {
        var host = _configService.GetConnectionInfo().Host?.TrimEnd('/') ?? string.Empty;
        var targetURL = $"{host}/api/ScriptResults";

        try
        {
            using var handler = new HttpClientHandler
            {
#if DEBUG
                ServerCertificateCustomValidationCallback = HttpClientHandler.DangerousAcceptAnyServerCertificateValidator
#endif
            };
            using var httpClient = new HttpClient(handler);
            httpClient.DefaultRequestHeaders.Add(AppConstants.ExpiringTokenHeaderName, expiringToken);
            httpClient.DefaultRequestHeaders.Add("X-Requested-With", "XMLHttpRequest");

            using var response = await httpClient.PostAsJsonAsync(targetURL, result);

            if (!response.IsSuccessStatusCode)
            {
                _logger.LogError("Failed to send script results. Status Code: {responseStatusCode}", response.StatusCode);
                return default;
            }

            var content = await response.Content.ReadAsStringAsync();
            return JsonSerializer.Deserialize<ScriptResultResponse>(content, JsonSerializerHelper.CaseInsensitiveOptions);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to send script results to {targetURL} via HTTP. Will fall back to SignalR.", targetURL);
            return default;
        }
    }
}