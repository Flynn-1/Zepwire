using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.DependencyInjection;
using Zepwire.Shared.Enums;
using System;
using System.Collections.Concurrent;
using System.Threading.Tasks;

namespace Zepwire.Agent.Services;

public interface IScriptingShellFactory
{
    Task<IExternalScriptingShell> GetOrCreateExternalShell(ScriptingShell shell, string senderConnectionId, bool runAsSystem);
    IPsCoreShell GetOrCreatePsCoreShell(string senderConnectionId, bool runAsSystem);
}

internal class ScriptingShellFactory : IScriptingShellFactory
{
    private readonly MemoryCache _sessionCache = new(new MemoryCacheOptions());
    private readonly ConcurrentDictionary<string, IExternalScriptingShell> _activeExternalShells = new();
    private readonly ConcurrentDictionary<string, IPsCoreShell> _activePsCoreShells = new();
    private readonly IServiceProvider _serviceProvider;

    public ScriptingShellFactory(IServiceProvider serviceProvider)
    {
        _serviceProvider = serviceProvider;
    }
    public IPsCoreShell GetOrCreatePsCoreShell(string senderConnectionId, bool runAsSystem)
    {
        var cacheKey = $"{senderConnectionId}-{runAsSystem}";
        if (_sessionCache.TryGetValue(cacheKey, out var result) &&
            result is IPsCoreShell shell &&
            !shell.IsDisposed)
        {
            return shell;
        }

        var groupKey = $"{runAsSystem}";
        if (_activePsCoreShells.TryRemove(groupKey, out var previousShell))
        {
            try
            {
                if (!previousShell.IsDisposed)
                {
                    previousShell.Dispose();
                }
            }
            catch { }
        }

        shell = _serviceProvider.GetRequiredService<IPsCoreShell>();
        shell.SenderConnectionId = senderConnectionId;
        shell.RunAsSystem = runAsSystem;
        _sessionCache.Set(cacheKey, shell, GetEntryOptions());
        _activePsCoreShells[groupKey] = shell;
        return shell;
    }

    public async Task<IExternalScriptingShell> GetOrCreateExternalShell(
        ScriptingShell shell,
        string senderConnectionId,
        bool runAsSystem)
    {
        var cacheKey = $"{shell}-{senderConnectionId}-{runAsSystem}";
        if (_sessionCache.TryGetValue(cacheKey, out var result) &&
            result is IExternalScriptingShell scriptingShell &&
            !scriptingShell.IsDisposed)
        {
            return scriptingShell;
        }

        // Clean up previous external shell for this shell type so abandoned cmd.exe/powershell.exe processes do not accumulate in Task Manager
        var groupKey = $"{shell}-{runAsSystem}";
        if (_activeExternalShells.TryRemove(groupKey, out var previousShell))
        {
            try
            {
                if (!previousShell.IsDisposed)
                {
                    previousShell.Dispose();
                }
            }
            catch { }
        }

        var session = _serviceProvider.GetRequiredService<IExternalScriptingShell>();

        switch (shell)
        {
            case ScriptingShell.WinPS:
                await session.Init(shell, "powershell.exe", "\r\n", senderConnectionId, runAsSystem);
                break;
            case ScriptingShell.Bash:
                await session.Init(shell, "bash", "\n", senderConnectionId, runAsSystem);
                break;
            case ScriptingShell.CMD:
                await session.Init(shell, "cmd.exe", "\r\n", senderConnectionId, runAsSystem);
                break;
            default:
                throw new ArgumentException($"Unknown external scripting shell type: {shell}");
        }

        _sessionCache.Set(cacheKey, session, GetEntryOptions());
        _activeExternalShells[groupKey] = session;
        return session;
    }

    private MemoryCacheEntryOptions GetEntryOptions()
    {
        var options = new MemoryCacheEntryOptions()
        {
            SlidingExpiration = TimeSpan.FromMinutes(10),
        };
        options.PostEvictionCallbacks.Add(new PostEvictionCallbackRegistration()
        {
            EvictionCallback = (key, value, reason, state) =>
            {
                if (value is IDisposable disposable)
                {
                    try
                    {
                        disposable.Dispose();
                    }
                    catch { }
                }
            }
        });

        return options;
    }
}
