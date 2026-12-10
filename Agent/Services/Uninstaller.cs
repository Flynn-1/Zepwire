using Zepwire.Shared.Utilities;
using System;
using System.Diagnostics;
using System.IO;

namespace Zepwire.Agent.Services;

public interface IUninstaller
{
    void UninstallAgent();
}

public class Uninstaller : IUninstaller
{
    public void UninstallAgent()
    {
        if (EnvironmentHelper.IsWindows)
        {
            // 1. Gracefully close & kill Zepwire_Desktop.exe tray application process
            RunCommand("cmd.exe", "/c taskkill /im Zepwire_Desktop.exe & timeout /t 1 /nobreak >nul & taskkill /f /im Zepwire_Desktop.exe /t");

            // 2. Stop and delete Agent service
            RunCommand("cmd.exe", "/c sc stop Zepwire_Service");
            RunCommand("cmd.exe", "/c sc delete Zepwire_Service");

            // 3. Stop and delete Server service (if it exists)
            RunCommand("cmd.exe", "/c sc stop Zepwire_Server");
            RunCommand("cmd.exe", "/c sc delete Zepwire_Server");

            var view = Environment.Is64BitOperatingSystem ?
                "/reg:64" :
                "/reg:32";

            // 4. Delete uninstall registry keys for both Agent and Server (both 64-bit and 32-bit hives)
            RunCommand("cmd.exe", @"/c REG DELETE HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\ZepwireAgent /f /reg:64");
            RunCommand("cmd.exe", @"/c REG DELETE HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\ZepwireAgent /f /reg:32");
            RunCommand("cmd.exe", @"/c REG DELETE HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\Zepwire /f /reg:64");
            RunCommand("cmd.exe", @"/c REG DELETE HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\Zepwire /f /reg:32");
            RunCommand("cmd.exe", @"/c REG DELETE HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\Zepwire_Server /f /reg:64");
            RunCommand("cmd.exe", @"/c REG DELETE HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\Zepwire_Server /f /reg:32");

            // 5. Delete startup registry keys
            RunCommand("cmd.exe", @"/c REG DELETE HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\Run /v Zepwire_Desktop /f /reg:64");
            RunCommand("cmd.exe", @"/c REG DELETE HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\Run /v Zepwire_Desktop /f /reg:32");
            RunCommand("cmd.exe", @"/c REG DELETE HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\Run /v ZepwireTray /f /reg:64");
            RunCommand("cmd.exe", @"/c REG DELETE HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\Run /v ZepwireTray /f /reg:32");

            // 6. Clean up files
            var agentDir = Path.GetDirectoryName(typeof(Uninstaller).Assembly.Location) ?? AppDomain.CurrentDomain.BaseDirectory;
            var programFiles = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
            var serverDir = Path.Combine(programFiles, "Zepwire_Server");

            string cmd;
            var agentProcessName = Process.GetCurrentProcess().ProcessName;
            if (Directory.Exists(serverDir))
            {
                cmd = $"/c timeout 3 & taskkill /f /im Zepwire_Desktop.exe & taskkill /f /im \"{agentProcessName}.exe\" & rd /s /q \"{agentDir}\" & rd /s /q \"{serverDir}\"";
            }
            else
            {
                cmd = $"/c timeout 3 & taskkill /f /im Zepwire_Desktop.exe & taskkill /f /im \"{agentProcessName}.exe\" & rd /s /q \"{agentDir}\"";
            }
            
            Process.Start(new ProcessStartInfo
            {
                FileName = "cmd.exe",
                Arguments = cmd,
                CreateNoWindow = true,
                UseShellExecute = false,
                Verb = "runas" // Request elevation fallback if user runs it interactively
            });
        }
        else if (EnvironmentHelper.IsLinux)
        {
            var linuxScript = @"sleep 1
pkill -f 'Zepwire_Desktop' 2>/dev/null || true
pkill -f 'Zepwire.Desktop.UI' 2>/dev/null || true
systemctl stop zepwire-agent 2>/dev/null || true
systemctl disable zepwire-agent 2>/dev/null || true
rm -f /etc/systemd/system/zepwire-agent.service 2>/dev/null || true
systemctl daemon-reload 2>/dev/null || true
rm -rf /usr/local/bin/Zepwire 2>/dev/null || true
pkill -f 'Zepwire_Agent' 2>/dev/null || true
";
            StartDetachedShell("/bin/sh", linuxScript);
        }
        else if (EnvironmentHelper.IsMac)
        {
            var macScript = @"sleep 1
for plist in com.zepwire.agent.plist com.zepwire.server.plist; do
    PLIST_PATH=""/Library/LaunchDaemons/$plist""
    if [ -f ""$PLIST_PATH"" ]; then
        launchctl bootout system ""$PLIST_PATH"" 2>/dev/null || true
        launchctl unload -w ""$PLIST_PATH"" 2>/dev/null || true
        rm -f ""$PLIST_PATH"" 2>/dev/null || true
    fi
done

ACTIVE_USER=$(stat -f '%Su' /dev/console 2>/dev/null || echo '')
ACTIVE_UID=$(id -u ""$ACTIVE_USER"" 2>/dev/null || echo '')
if [ -n ""$ACTIVE_UID"" ] && [ -f ""/Library/LaunchAgents/com.zepwire.tray.plist"" ]; then
    launchctl bootout ""gui/$ACTIVE_UID"" ""/Library/LaunchAgents/com.zepwire.tray.plist"" 2>/dev/null || true
    launchctl asuser ""$ACTIVE_UID"" launchctl unload ""/Library/LaunchAgents/com.zepwire.tray.plist"" 2>/dev/null || true
fi
rm -f /Library/LaunchAgents/com.zepwire.tray.plist 2>/dev/null || true

pkill -f 'Zepwire_Desktop' 2>/dev/null || true
pkill -f 'Zepwire.Desktop.UI' 2>/dev/null || true
pkill -f 'Zepwire_Agent' 2>/dev/null || true
pkill -f 'Zepwire Agent' 2>/dev/null || true
sleep 1

rm -rf '/Applications/Zepwire Agent.app' 2>/dev/null || true
rm -rf '/Library/Application Support/Zepwire' 2>/dev/null || true
rm -f /usr/local/bin/cliclick 2>/dev/null || true
rm -rf /Library/Logs/Zepwire /var/log/zepwire 2>/dev/null || true
pkgutil --forget com.zepwire.agent 2>/dev/null || true
";
            StartDetachedShell("/bin/bash", macScript);
        }
        Environment.Exit(0);
    }

    private void StartDetachedShell(string shellPath, string scriptContent)
    {
        try
        {
            var tempScript = Path.Combine(Path.GetTempPath(), $"zepwire_uninstall_{Guid.NewGuid():N}.sh");
            var options = new FileStreamOptions
            {
                Mode = FileMode.CreateNew,
                Access = FileAccess.Write,
                Share = FileShare.None
            };
            if (!OperatingSystem.IsWindows())
            {
                options.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute;
            }
            using (var fs = new FileStream(tempScript, options))
            using (var sw = new StreamWriter(fs, new System.Text.UTF8Encoding(encoderShouldEmitUTF8Identifier: false)))
            {
                sw.Write($"#!{shellPath}\n{scriptContent}\nrm -f \"{tempScript}\" 2>/dev/null || true\n");
            }
            if (!OperatingSystem.IsWindows())
            {
                File.SetUnixFileMode(tempScript, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
            }
            Process.Start(new ProcessStartInfo
            {
                FileName = shellPath,
                Arguments = $"-c \"nohup \\\"{tempScript}\\\" >/dev/null 2>&1 &\"",
                CreateNoWindow = true,
                UseShellExecute = false
            });
        }
        catch (Exception ex)
        {
            System.Diagnostics.Trace.WriteLine($"Failed to start detached uninstaller: {ex.Message}");
        }
    }

    private void RunCommand(string file, string args)
    {
        try
        {
            using var p = Process.Start(new ProcessStartInfo
            {
                FileName = file,
                Arguments = args,
                CreateNoWindow = true,
                UseShellExecute = false,
                WindowStyle = ProcessWindowStyle.Hidden
            });
            p?.WaitForExit(3000);
        }
        catch (Exception ex)
        {
            System.Diagnostics.Trace.WriteLine($"Uninstaller command failed: {ex.Message}");
        }
    }
}
