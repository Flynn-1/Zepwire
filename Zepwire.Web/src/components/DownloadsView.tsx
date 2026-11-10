import { AdminUser } from '../types';
import { Download, Monitor, Shield } from 'lucide-react';
import { useState, useEffect } from 'react';

export default function DownloadsView({ adminUser }: { adminUser: AdminUser }) {
  const [activeOrgId, setActiveOrgId] = useState<string>(
    localStorage.getItem('activeOrgId') || adminUser?.organizationId || ''
  );
  const [version, setVersion] = useState("...");

  useEffect(() => {
    const handleOrgSwitch = (e: Event) => {
      const customEvent = e as CustomEvent<{ orgId?: string }>;
      const newOrg = customEvent.detail?.orgId || localStorage.getItem('activeOrgId') || adminUser?.organizationId || '';
      setActiveOrgId(newOrg);
    };
    window.addEventListener('zepwire_org_switched', handleOrgSwitch);
    return () => window.removeEventListener('zepwire_org_switched', handleOrgSwitch);
  }, [adminUser?.organizationId]);

  const orgId = activeOrgId || adminUser?.organizationId || '';

  useEffect(() => {
    fetch('/api/SystemInfo/Version')
      .then(res => res.text())
      .then(data => setVersion(data.replace(/^"|"$/g, '').trim()))
      .catch(() => setVersion("Unknown"));
  }, []);

  return (
    <div className="w-full space-y-6">
      {/* Header */}
      <div className="flex items-center gap-4">
        <div>
          <h2 className="font-sans text-2xl font-bold tracking-tight text-slate-900 dark:text-white">Downloads</h2>
          <p className="font-sans text-xs mt-1 text-slate-500 dark:text-slate-400">Download agents and clients for remote management.</p>
        </div>
        {version !== "..." && version !== "Unknown" && (
          <span className="px-2.5 py-1 rounded-full bg-slate-100 dark:bg-slate-800 text-[10px] font-bold font-mono text-slate-600 dark:text-slate-300">
            v{version}
          </span>
        )}
      </div>

      {/* 2-Column Grid Layout: Portable Clients & Resident Agents */}
      <div className="grid grid-cols-1 lg:grid-cols-2 gap-6">
        
        {/* Column 1: Portable Support Clients */}
        <div className="p-8 rounded-xl border border-slate-200 dark:border-slate-850 bg-white dark:bg-slate-900 shadow-sm flex flex-col justify-between">
          <div className="space-y-6">
            <div className="flex items-center gap-3.5 pb-4 border-b border-slate-100 dark:border-slate-850">
              <div className="w-11 h-11 rounded bg-sky-50 dark:bg-sky-950/30 text-sky-650 dark:text-sky-400 flex items-center justify-center shrink-0">
                <Monitor size={22} />
              </div>
              <div>
                <h3 className="font-bold text-base text-slate-900 dark:text-white">Portable Support Clients</h3>
                <p className="text-xs text-slate-500 dark:text-slate-400 mt-0.5">Instant sharing. No install required.</p>
              </div>
            </div>

            <div className="space-y-6">
              <div className="space-y-2">
                <span className="block font-bold text-xs font-mono text-slate-400 dark:text-slate-500 uppercase tracking-wider">Windows (64-Bit)</span>
                <a href={`/api/ClientDownloads/Desktop/WindowsDesktop-x64/${orgId}`} target="_blank" rel="noreferrer" className="inline-flex items-center gap-2.5 text-sm font-semibold text-indigo-650 dark:text-indigo-400 hover:underline">
                  <Download size={16} /> Windows EXE
                </a>
              </div>
              
              <div className="space-y-2">
                <span className="block font-bold text-xs font-mono text-slate-400 dark:text-slate-500 uppercase tracking-wider">Windows (32-Bit)</span>
                <a href={`/api/ClientDownloads/Desktop/WindowsDesktop-x86/${orgId}`} target="_blank" rel="noreferrer" className="inline-flex items-center gap-2.5 text-sm font-semibold text-indigo-650 dark:text-indigo-400 hover:underline">
                  <Download size={16} /> Windows EXE
                </a>
              </div>

              <div className="space-y-2">
                <span className="block font-bold text-xs font-mono text-slate-400 dark:text-slate-500 uppercase tracking-wider">Linux 64-Bit</span>
                <a href={`/api/ClientDownloads/Desktop/UbuntuDesktop/${orgId}`} target="_blank" rel="noreferrer" className="inline-flex items-center gap-2.5 text-sm font-semibold text-indigo-650 dark:text-indigo-400 hover:underline">
                  <Download size={16} /> Ubuntu Executable
                </a>
              </div>

              <div className="space-y-2">
                <span className="block font-bold text-xs font-mono text-slate-400 dark:text-slate-500 uppercase tracking-wider">macOS Apple Silicon (arm64)</span>
                <a href={`/api/ClientDownloads/Desktop/MacOS-arm64/${orgId}`} target="_blank" rel="noreferrer" className="inline-flex items-center gap-2.5 text-sm font-semibold text-indigo-650 dark:text-indigo-400 hover:underline">
                  <Download size={16} /> macOS Executable
                </a>
              </div>

              <div className="space-y-2">
                <span className="block font-bold text-xs font-mono text-slate-400 dark:text-slate-500 uppercase tracking-wider">macOS Intel (x64)</span>
                <a href={`/api/ClientDownloads/Desktop/MacOS-x64/${orgId}`} target="_blank" rel="noreferrer" className="inline-flex items-center gap-2.5 text-sm font-semibold text-indigo-650 dark:text-indigo-400 hover:underline">
                  <Download size={16} /> macOS Executable
                </a>
              </div>
            </div>
          </div>
        </div>

        {/* Column 2: Resident Agents (unattended background services) */}
        <div className="p-8 rounded-xl border border-slate-200 dark:border-slate-850 bg-white dark:bg-slate-900 shadow-sm space-y-6">
          <div className="flex items-center gap-3.5 pb-4 border-b border-slate-100 dark:border-slate-850">
            <div className="w-11 h-11 rounded bg-indigo-50 dark:bg-indigo-950/30 text-indigo-650 dark:text-indigo-400 flex items-center justify-center shrink-0">
              <Shield size={22} />
            </div>
            <div>
              <h3 className="font-bold text-base text-slate-900 dark:text-white">Resident Agents</h3>
              <p className="text-xs text-slate-500 dark:text-slate-400 mt-0.5">Background service for remote access.</p>
            </div>
          </div>

          <div className="space-y-6">
            
            {/* Windows */}
            <div className="space-y-2">
              <span className="block font-bold text-xs font-mono text-slate-400 dark:text-slate-500 uppercase tracking-wider">Windows 10 / 11</span>
              <div className="flex flex-col gap-2 pl-0.5">
                <a href={`/api/ClientDownloads/WindowsExeInstaller/${orgId}`} target="_blank" rel="noreferrer" className="inline-flex items-center gap-2.5 text-sm font-semibold text-indigo-650 dark:text-indigo-400 hover:underline">
                  <Download size={15} /> Standalone Installer (.exe)
                </a>
                <a href={`/api/ClientDownloads/WindowsInstaller/${orgId}`} target="_blank" rel="noreferrer" className="inline-flex items-center gap-2.5 text-sm font-semibold text-indigo-650 dark:text-indigo-400 hover:underline">
                  <Download size={15} /> PowerShell Installer (.ps1)
                </a>
                <a href={`/api/ClientDownloads/WindowsMsiInstaller/${orgId}`} target="_blank" rel="noreferrer" className="inline-flex items-center gap-2.5 text-sm font-semibold text-indigo-650 dark:text-indigo-400 hover:underline">
                  <Download size={15} /> Windows MSI Installer (.msi)
                </a>
              </div>
            </div>

            {/* Linux */}
            <div className="space-y-2">
              <span className="block font-bold text-xs font-mono text-slate-400 dark:text-slate-500 uppercase tracking-wider">Linux 64-Bit</span>
              <div className="flex flex-col gap-2 pl-0.5">
                <a href={`/api/ClientDownloads/LinuxInstaller-x64/${orgId}`} target="_blank" rel="noreferrer" className="inline-flex items-center gap-2.5 text-sm font-semibold text-indigo-650 dark:text-indigo-400 hover:underline">
                  <Download size={15} /> Universal Linux x64 Self-Extracting Installer (.bin)
                </a>
              </div>
            </div>

            {/* macOS arm64 */}
            <div className="space-y-2">
              <span className="block font-bold text-xs font-mono text-slate-400 dark:text-slate-500 uppercase tracking-wider">macOS Apple Silicon arm64 (M1/M2/M3/M4)</span>
              <div className="flex flex-col gap-2 pl-0.5">
                <a href={`/api/ClientDownloads/MacOSPkg-arm64/${orgId}`} target="_blank" rel="noreferrer" className="inline-flex items-center gap-2.5 text-sm font-semibold text-indigo-650 dark:text-indigo-400 hover:underline">
                  <Download size={15} /> macOS Apple Silicon PKG Installer (.pkg)
                </a>
                <a href={`/api/ClientDownloads/MacOSDmg-arm64/${orgId}`} target="_blank" rel="noreferrer" className="inline-flex items-center gap-2.5 text-sm font-semibold text-indigo-650 dark:text-indigo-400 hover:underline">
                  <Download size={15} /> macOS Apple Silicon Disk Image (.dmg)
                </a>
                <a href={`/api/ClientDownloads/MacOSInstaller-arm64/${orgId}`} target="_blank" rel="noreferrer" className="inline-flex items-center gap-2.5 text-xs text-slate-500 hover:underline">
                  <Download size={13} /> macOS arm64 Bash Installer (.sh)
                </a>
              </div>
            </div>

            {/* macOS x64 */}
            <div className="space-y-2">
              <span className="block font-bold text-xs font-mono text-slate-400 dark:text-slate-500 uppercase tracking-wider">macOS Intel x64</span>
              <div className="flex flex-col gap-2 pl-0.5">
                <a href={`/api/ClientDownloads/MacOSPkg-x64/${orgId}`} target="_blank" rel="noreferrer" className="inline-flex items-center gap-2.5 text-sm font-semibold text-indigo-650 dark:text-indigo-400 hover:underline">
                  <Download size={15} /> macOS Intel PKG Installer (.pkg)
                </a>
                <a href={`/api/ClientDownloads/MacOSDmg-x64/${orgId}`} target="_blank" rel="noreferrer" className="inline-flex items-center gap-2.5 text-sm font-semibold text-indigo-650 dark:text-indigo-400 hover:underline">
                  <Download size={15} /> macOS Intel Disk Image (.dmg)
                </a>
                <a href={`/api/ClientDownloads/MacOSInstaller-x64/${orgId}`} target="_blank" rel="noreferrer" className="inline-flex items-center gap-2.5 text-xs text-slate-500 hover:underline">
                  <Download size={13} /> macOS x64 Bash Installer (.sh)
                </a>
              </div>
            </div>

            {/* macOS Uninstaller */}
            <div className="space-y-2 pt-3 border-t border-slate-100 dark:border-slate-800">
              <span className="block font-bold text-xs font-mono text-slate-400 dark:text-slate-500 uppercase tracking-wider">macOS Removal &amp; Cleanup</span>
              <div className="flex flex-col gap-2 pl-0.5">
                <a 
                  href="/api/ClientDownloads/MacOSUninstaller" 
                  download="uninstall-mac.sh"
                  target="_blank" 
                  rel="noreferrer" 
                  className="inline-flex items-center gap-2.5 text-sm font-semibold text-rose-600 dark:text-rose-400 hover:underline"
                >
                  <Download size={15} /> macOS Complete Uninstaller (.sh)
                </a>
                <p className="text-[11px] text-slate-500 dark:text-slate-400 leading-normal">
                  Stops all running Zepwire processes, unloads LaunchDaemons &amp; LaunchAgents, deletes application files, and clears PKG receipts. Run with <code className="px-1.5 py-0.5 rounded bg-slate-100 dark:bg-slate-800 text-[11px] font-mono text-slate-700 dark:text-slate-300">sudo bash uninstall-mac.sh</code>.
                </p>
              </div>
            </div>

          </div>
        </div>



      </div>
    </div>
  );
}
