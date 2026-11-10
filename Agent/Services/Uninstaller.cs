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
            RunCommand("pkill", "-f Zepwire_Desktop");
            Process.Start("sudo", "systemctl stop zepwire-agent")?.WaitForExit();
            Directory.Delete("/usr/local/bin/Zepwire", true);
            File.Delete("/etc/systemd/system/zepwire-agent.service");
            Process.Start("sudo", "systemctl daemon-reload")?.WaitForExit();
        }
        else if (EnvironmentHelper.IsMac)
        {
            RunCommand("pkill", "-f Zepwire_Desktop");
            RunCommand("pkill", "-f Zepwire_Agent");
            RunCommand("launchctl", "bootout system /Library/LaunchDaemons/com.zepwire.agent.plist");
            RunCommand("launchctl", "bootout system /Library/LaunchDaemons/com.zepwire.server.plist");
            RunCommand("launchctl", "bootout gui/501 /Library/LaunchAgents/com.zepwire.tray.plist");
            RunCommand("launchctl", "unload -w /Library/LaunchDaemons/com.zepwire.agent.plist");
            RunCommand("launchctl", "unload -w /Library/LaunchDaemons/com.zepwire.server.plist");

            try { File.Delete("/Library/LaunchDaemons/com.zepwire.agent.plist"); } catch { }
            try { File.Delete("/Library/LaunchDaemons/com.zepwire.server.plist"); } catch { }
            try { File.Delete("/Library/LaunchAgents/com.zepwire.tray.plist"); } catch { }
            try { if (Directory.Exists("/Applications/Zepwire Agent.app")) Directory.Delete("/Applications/Zepwire Agent.app", true); } catch { }
            try { if (Directory.Exists("/Library/Application Support/Zepwire")) Directory.Delete("/Library/Application Support/Zepwire", true); } catch { }
            try { if (File.Exists("/usr/local/bin/cliclick")) File.Delete("/usr/local/bin/cliclick"); } catch { }

            RunCommand("pkgutil", "--forget com.zepwire.agent");
        }
        Environment.Exit(0);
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
