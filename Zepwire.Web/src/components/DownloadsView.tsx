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
 <h2 className="font-sans text-2xl font-semibold tracking-tight text-[var(--text-primary)]">Downloads</h2>
 <p className="font-sans text-xs mt-1 text-[var(--text-muted)]">Download agents and clients for remote management.</p>
        </div>
        {version !== "..." && version !== "Unknown" && (
 <span className="px-2.5 py-1 rounded-full bg-[var(--input-bg)] text-xs font-medium font-mono tabular-nums text-[var(--text-muted)] ">
            v{version}
          </span>
        )}
      </div>

      {/* 2-Column Grid Layout: Portable Clients & Resident Agents */}
 <div className="grid grid-cols-1 lg:grid-cols-2 gap-6">
        
        {/* Column 1: Portable Support Clients */}
 <div className="p-8 rounded-xl border border-[var(--border)] bg-[var(--bg-surface)] shadow-sm flex flex-col justify-between">
 <div className="space-y-6">
 <div className="flex items-center gap-3.5 pb-4 border-b border-[var(--border)]">
 <div className="squircle w-11 h-11 rounded-[12px] bg-sky-500/10 text-sky-500 flex items-center justify-center shrink-0">
                <Monitor size={22} />
              </div>
              <div>
 <h3 className="font-medium text-base text-[var(--text-primary)]">Portable Support Clients</h3>
 <p className="text-xs text-[var(--text-muted)] mt-0.5">Instant sharing. No install required.</p>
              </div>
            </div>

 <div className="space-y-6">
 <div className="space-y-2">
 <span className="block font-medium text-xs font-mono tabular-nums text-[var(--text-muted)] ">Windows (64-Bit)</span>
 <a href={`/api/ClientDownloads/Desktop/WindowsDesktop-x64/${orgId}`} target="_blank" rel="noreferrer" className="inline-flex items-center gap-2.5 text-sm font-semibold text-[var(--accent)] hover:underline">
                  <Download size={16} /> Windows EXE
                </a>
              </div>
              
 <div className="space-y-2">
 <span className="block font-medium text-xs font-mono tabular-nums text-[var(--text-muted)] ">Windows (32-Bit)</span>
 <a href={`/api/ClientDownloads/Desktop/WindowsDesktop-x86/${orgId}`} target="_blank" rel="noreferrer" className="inline-flex items-center gap-2.5 text-sm font-semibold text-[var(--accent)] hover:underline">
                  <Download size={16} /> Windows EXE
                </a>
              </div>

 <div className="space-y-2">
 <span className="block font-medium text-xs font-mono tabular-nums text-[var(--text-muted)] ">Linux 64-Bit</span>
 <a href={`/api/ClientDownloads/Desktop/UbuntuDesktop/${orgId}`} target="_blank" rel="noreferrer" className="inline-flex items-center gap-2.5 text-sm font-semibold text-[var(--accent)] hover:underline">
                  <Download size={16} /> Ubuntu Executable
                </a>
              </div>

 <div className="space-y-2">
 <span className="block font-medium text-xs font-mono tabular-nums text-[var(--text-muted)] ">macOS Apple Silicon (arm64)</span>
 <a href={`/api/ClientDownloads/Desktop/MacOS-arm64/${orgId}`} target="_blank" rel="noreferrer" className="inline-flex items-center gap-2.5 text-sm font-semibold text-[var(--accent)] hover:underline">
                  <Download size={16} /> macOS Executable
                </a>
              </div>

 <div className="space-y-2">
 <span className="block font-medium text-xs font-mono tabular-nums text-[var(--text-muted)] ">macOS Intel (x64)</span>
 <a href={`/api/ClientDownloads/Desktop/MacOS-x64/${orgId}`} target="_blank" rel="noreferrer" className="inline-flex items-center gap-2.5 text-sm font-semibold text-[var(--accent)] hover:underline">
                  <Download size={16} /> macOS Executable
                </a>
              </div>
            </div>
          </div>
        </div>

        {/* Column 2: Resident Agents (unattended background services) */}
 <div className="p-8 rounded-xl border border-[var(--border)] bg-[var(--bg-surface)] shadow-sm space-y-6">
 <div className="flex items-center gap-3.5 pb-4 border-b border-[var(--border)]">
 <div className="squircle w-11 h-11 rounded-[12px] bg-indigo-500/10 text-[var(--accent)] flex items-center justify-center shrink-0">
              <Shield size={22} />
            </div>
            <div>
 <h3 className="font-medium text-base text-[var(--text-primary)]">Resident Agents</h3>
 <p className="text-xs text-[var(--text-muted)] mt-0.5">Background service for remote access.</p>
            </div>
          </div>

 <div className="space-y-6">
            
            {/* Windows */}
 <div className="space-y-2">
 <span className="block font-medium text-xs font-mono tabular-nums text-[var(--text-muted)] ">Windows 10 / 11</span>
 <div className="flex flex-col gap-2 pl-0.5">
 <a href={`/api/ClientDownloads/WindowsExeInstaller/${orgId}`} target="_blank" rel="noreferrer" className="inline-flex items-center gap-2.5 text-sm font-semibold text-[var(--accent)] hover:underline">
                  <Download size={15} /> Standalone Installer (.exe)
                </a>
 <a href={`/api/ClientDownloads/WindowsInstaller/${orgId}`} target="_blank" rel="noreferrer" className="inline-flex items-center gap-2.5 text-sm font-semibold text-[var(--accent)] hover:underline">
                  <Download size={15} /> PowerShell Installer (.ps1)
                </a>
 <a href={`/api/ClientDownloads/WindowsMsiInstaller/${orgId}`} target="_blank" rel="noreferrer" className="inline-flex items-center gap-2.5 text-sm font-semibold text-[var(--accent)] hover:underline">
                  <Download size={15} /> Windows MSI Installer (.msi)
                </a>
              </div>
            </div>

            {/* Linux */}
 <div className="space-y-2">
 <span className="block font-medium text-xs font-mono tabular-nums text-[var(--text-muted)] ">Linux 64-Bit</span>
 <div className="flex flex-col gap-2 pl-0.5">
 <a href={`/api/ClientDownloads/LinuxInstaller-x64/${orgId}`} target="_blank" rel="noreferrer" className="inline-flex items-center gap-2.5 text-sm font-semibold text-[var(--accent)] hover:underline">
                  <Download size={15} /> Universal Linux x64 Self-Extracting Installer (.bin)
                </a>
              </div>
            </div>

            {/* macOS arm64 */}
 <div className="space-y-2">
 <span className="block font-medium text-xs font-mono tabular-nums text-[var(--text-muted)] ">macOS Apple Silicon arm64 (M1/M2/M3/M4)</span>
 <div className="flex flex-col gap-2 pl-0.5">
 <a href={`/api/ClientDownloads/MacOSPkg-arm64/${orgId}`} target="_blank" rel="noreferrer" className="inline-flex items-center gap-2.5 text-sm font-semibold text-[var(--accent)] hover:underline">
                  <Download size={15} /> macOS Apple Silicon PKG Installer (.pkg)
                </a>
 <a href={`/api/ClientDownloads/MacOSDmg-arm64/${orgId}`} target="_blank" rel="noreferrer" className="inline-flex items-center gap-2.5 text-sm font-semibold text-[var(--accent)] hover:underline">
                  <Download size={15} /> macOS Apple Silicon Disk Image (.dmg)
                </a>
 <a href={`/api/ClientDownloads/MacOSInstaller-arm64/${orgId}`} target="_blank" rel="noreferrer" className="inline-flex items-center gap-2.5 text-xs text-[var(--text-muted)] hover:underline">
                  <Download size={13} /> macOS arm64 Bash Installer (.sh)
                </a>
              </div>
            </div>

            {/* macOS x64 */}
 <div className="space-y-2">
 <span className="block font-medium text-xs font-mono tabular-nums text-[var(--text-muted)] ">macOS Intel x64</span>
 <div className="flex flex-col gap-2 pl-0.5">
 <a href={`/api/ClientDownloads/MacOSPkg-x64/${orgId}`} target="_blank" rel="noreferrer" className="inline-flex items-center gap-2.5 text-sm font-semibold text-[var(--accent)] hover:underline">
                  <Download size={15} /> macOS Intel PKG Installer (.pkg)
                </a>
 <a href={`/api/ClientDownloads/MacOSDmg-x64/${orgId}`} target="_blank" rel="noreferrer" className="inline-flex items-center gap-2.5 text-sm font-semibold text-[var(--accent)] hover:underline">
                  <Download size={15} /> macOS Intel Disk Image (.dmg)
                </a>
 <a href={`/api/ClientDownloads/MacOSInstaller-x64/${orgId}`} target="_blank" rel="noreferrer" className="inline-flex items-center gap-2.5 text-xs text-[var(--text-muted)] hover:underline">
                  <Download size={13} /> macOS x64 Bash Installer (.sh)
                </a>
              </div>
            </div>

            {/* macOS MDM PPPC Profile */}
 <div className="space-y-2 pt-3 border-t border-[var(--border)]">
 <span className="block font-medium text-xs font-mono tabular-nums text-[var(--text-muted)] ">macOS MDM Permissions (Zero-Touch)</span>
 <div className="flex flex-col gap-2 pl-0.5">
                <a
                  href={`/api/ClientDownloads/MacOSPppcProfile/${orgId}`}
                  download="Zepwire-Permissions.mobileconfig"
                  target="_blank"
                  rel="noreferrer"
 className="inline-flex items-center gap-2.5 text-sm font-semibold text-[var(--accent)] hover:underline"
                >
                  <Download size={15} /> MDM Privacy Profile (.mobileconfig)
                </a>
 <p className="text-[11px] text-[var(--text-muted)] leading-normal">
                  Deploy via Jamf, Intune, Kandji, or Mosyle to pre-approve Full Disk Access &amp; Accessibility for <code className="px-1.5 py-0.5 rounded bg-[var(--input-bg)] text-[11px] font-mono tabular-nums text-[var(--text-primary)]">com.zepwire.agent</code>.
                </p>
              </div>
            </div>

            {/* macOS Uninstaller */}
 <div className="space-y-2 pt-3 border-t border-[var(--border)]">
 <span className="block font-medium text-xs font-mono tabular-nums text-[var(--text-muted)] ">macOS Removal &amp; Cleanup</span>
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
 <p className="text-[11px] text-[var(--text-muted)] leading-normal">
 Stops all running Zepwire processes, unloads LaunchDaemons &amp; LaunchAgents, deletes application files, and clears PKG receipts. Run with <code className="px-1.5 py-0.5 rounded bg-[var(--input-bg)] text-[11px] font-mono tabular-nums text-[var(--text-primary)]">sudo bash uninstall-mac.sh</code>.
                </p>
              </div>
            </div>

          </div>
        </div>



      </div>
    </div>
  );
}
