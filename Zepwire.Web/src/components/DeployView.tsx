/* Legacy lint rules disabled for legacy code (pragmatic scoping) */
/* eslint-disable @typescript-eslint/no-explicit-any */
/* eslint-disable @typescript-eslint/no-unused-vars */
 
 
 
 
 

import { useState, useRef, useEffect } from 'react';
import { AdminUser } from '../types';
import { api } from '../lib/api';
import { Clipboard, Check, Upload, AlertCircle } from 'lucide-react';

export default function DeployView({ adminUser }: { adminUser: AdminUser }) {
  const [activeOrgId, setActiveOrgId] = useState<string>(
    localStorage.getItem('activeOrgId') || adminUser?.organizationId || ''
  );
  const [copiedId, setCopiedId] = useState<string | null>(null);
  const [uploadingArch, setUploadingArch] = useState<'x64' | 'x86' | null>(null);
  const [message, setMessage] = useState<{ text: string, type: 'success' | 'error' } | null>(null);
  const x64FileRef = useRef<HTMLInputElement>(null);
  const x86FileRef = useRef<HTMLInputElement>(null);
  
  useEffect(() => {
    const handleOrgSwitch = (e: any) => {
      const newOrg = e.detail?.orgId || localStorage.getItem('activeOrgId') || adminUser?.organizationId || '';
      setActiveOrgId(newOrg);
    };
    window.addEventListener('zepwire_org_switched', handleOrgSwitch);
    return () => window.removeEventListener('zepwire_org_switched', handleOrgSwitch);
  }, [adminUser?.organizationId]);

  const orgId = activeOrgId || adminUser?.organizationId || '';
  const baseUrl = window.location.origin + '/';

  const windowsScript = `irm '${baseUrl}api/ClientDownloads/WindowsInstaller/${orgId}'|iex`;
  
  const linuxBinScript = `curl -fsSL ${baseUrl}api/ClientDownloads/LinuxInstaller-x64/${orgId} -o /tmp/Zepwire_LinuxAgent_x64.bin && sudo bash /tmp/Zepwire_LinuxAgent_x64.bin`;
  const macArmScript = `curl -fsSL ${baseUrl}api/ClientDownloads/MacOSInstaller-arm64/${orgId} | sudo bash`;
  const macIntelScript = `curl -fsSL ${baseUrl}api/ClientDownloads/MacOSInstaller-x64/${orgId} | sudo bash`;
  const ubuntuScript = linuxBinScript;
  const manjaroScript = linuxBinScript;

  const winX64Uri = `${baseUrl}api/custom-binaries/win-x64/desktop/${orgId}`;
  const winX86Uri = `${baseUrl}api/custom-binaries/win-x86/desktop/${orgId}`;

  const handleCopy = async (text: string, id: string) => {
    try {
      await navigator.clipboard.writeText(text);
      setCopiedId(id);
      setTimeout(() => setCopiedId(null), 2000);
    } catch (err) {
      console.error("Failed to copy", err);
    }
  };

  const handleUpload = async (arch: 'x64' | 'x86', e: React.ChangeEvent<HTMLInputElement>) => {
    if (!e.target.files || !e.target.files[0]) return;
    const file = e.target.files[0];
    
    setUploadingArch(arch);
    setMessage(null);
    try {
      await api.uploadCustomBinary(arch, file);
      setMessage({ text: `Custom binary for ${arch} uploaded successfully.`, type: 'success' });
    } catch (err: any) {
      setMessage({ text: err.message || `Failed to upload ${arch} binary.`, type: 'error' });
    } finally {
      setUploadingArch(null);
      if (e.target) {
        e.target.value = '';
      }
    }
  };

  return (
    <div className="max-w-4xl mx-auto space-y-8">
      <div>
        <h2 className="font-sans text-2xl font-bold text-slate-900 tracking-tight">Deploy</h2>
        <p className="font-sans text-xs text-slate-500 mt-1">Copy and paste on a remote computer to install the agent.</p>
      </div>

      {message && (
        <div className={`p-4 rounded-md font-sans text-sm ${message.type === 'success' ? 'bg-emerald-50 text-emerald-700 border border-emerald-200' : 'bg-red-50 text-red-700 border border-red-200'}`}>
          {message.text}
        </div>
      )}

      <div className="bg-white p-8 rounded-xl border border-slate-200 shadow-sm space-y-6">
        <h3 className="font-bold text-lg text-emerald-600 mb-2">Persistent Agents</h3>
        
        <div className="space-y-4">
          <div>
            <label className="block text-sm font-semibold text-slate-800 mb-1">Windows 10/11 (32-Bit and 64-Bit)</label>
            <div className="flex gap-2">
              <input type="text" readOnly value={windowsScript} className="flex-1 bg-slate-50 border border-slate-300 rounded-md px-3 py-2 text-sm text-slate-600 font-mono outline-none" />
              <button onClick={() => handleCopy(windowsScript, 'win')} className="px-4 py-2 bg-sky-600 hover:bg-sky-700 text-white rounded-md transition-colors flex items-center justify-center min-w-[48px]">
                {copiedId === 'win' ? <Check size={18} /> : <Clipboard size={18} />}
              </button>
            </div>
          </div>

          <div>
            <label className="block text-sm font-semibold text-slate-800 mb-1">Universal Linux (Ubuntu, Debian, RHEL, CentOS, Fedora, Arch, Manjaro, etc.)</label>
            <div className="flex gap-2">
              <input type="text" readOnly value={linuxBinScript} className="flex-1 bg-slate-50 border border-slate-300 rounded-md px-3 py-2 text-sm text-slate-600 font-mono outline-none" />
              <button onClick={() => handleCopy(linuxBinScript, 'linux')} className="px-4 py-2 bg-sky-600 hover:bg-sky-700 text-white rounded-md transition-colors flex items-center justify-center min-w-[48px]">
                {copiedId === 'linux' ? <Check size={18} /> : <Clipboard size={18} />}
              </button>
            </div>
          </div>

          <div>
            <label className="block text-sm font-semibold text-slate-800 mb-1">macOS Apple Silicon (M1/M2/M3/M4)</label>
            <div className="flex gap-2">
              <input type="text" readOnly value={macArmScript} className="flex-1 bg-slate-50 border border-slate-300 rounded-md px-3 py-2 text-sm text-slate-600 font-mono outline-none" />
              <button onClick={() => handleCopy(macArmScript, 'mac-arm')} className="px-4 py-2 bg-sky-600 hover:bg-sky-700 text-white rounded-md transition-colors flex items-center justify-center min-w-[48px]">
                {copiedId === 'mac-arm' ? <Check size={18} /> : <Clipboard size={18} />}
              </button>
            </div>
          </div>

          <div>
            <label className="block text-sm font-semibold text-slate-800 mb-1">macOS Intel (x64)</label>
            <div className="flex gap-2">
              <input type="text" readOnly value={macIntelScript} className="flex-1 bg-slate-50 border border-slate-300 rounded-md px-3 py-2 text-sm text-slate-600 font-mono outline-none" />
              <button onClick={() => handleCopy(macIntelScript, 'mac-intel')} className="px-4 py-2 bg-sky-600 hover:bg-sky-700 text-white rounded-md transition-colors flex items-center justify-center min-w-[48px]">
                {copiedId === 'mac-intel' ? <Check size={18} /> : <Clipboard size={18} />}
              </button>
            </div>
          </div>
        </div>
      </div>

      <div className="bg-white p-8 rounded-xl border border-slate-200 shadow-sm space-y-6">
        <div>
          <h3 className="font-bold text-lg text-emerald-600 mb-2">Attended Support</h3>
          <p className="text-sm text-slate-500 mb-2">
            You can upload custom versions of the attended support client (i.e. "Zepwire_Desktop.exe") 
            and send the download link to end-users when they need support. For example, you could sign 
            the EXE with a commercial certificate so the end-user (hopefully) doesn't see a SmartScreen warning about the file.
          </p>
          <p className="text-sm text-amber-600 font-semibold">
            NOTE: These binaries must be manually updated each time a new Docker image is pulled.
          </p>
        </div>

        <div className="space-y-6">
          <div className="space-y-2 border border-slate-200 rounded-lg p-4 bg-slate-50">
            <div className="flex items-center justify-between">
              <label className="block text-sm font-semibold text-slate-800">Windows 10/11 (64-Bit)</label>
              {adminUser.isServerAdmin && (
                <div className="flex items-center gap-2">
                  <input type="file" ref={x64FileRef} className="hidden" accept=".exe" onChange={e => handleUpload('x64', e)} />
                  <button onClick={() => x64FileRef.current?.click()} disabled={uploadingArch === 'x64'} className="text-xs px-3 py-1.5 bg-white border border-slate-300 text-slate-700 font-semibold rounded hover:bg-slate-100 transition-colors flex items-center gap-1">
                    <Upload size={14} /> {uploadingArch === 'x64' ? 'Uploading...' : 'Upload Binary'}
                  </button>
                </div>
              )}
            </div>
            <div className="flex gap-2">
              <input type="text" readOnly value={winX64Uri} className="flex-1 bg-white border border-slate-300 rounded-md px-3 py-2 text-sm text-slate-600 font-mono outline-none" />
              <button onClick={() => handleCopy(winX64Uri, 'win64-uri')} className="px-4 py-2 bg-sky-600 hover:bg-sky-700 text-white rounded-md transition-colors flex items-center justify-center min-w-[48px]">
                {copiedId === 'win64-uri' ? <Check size={18} /> : <Clipboard size={18} />}
              </button>
            </div>
          </div>

          <div className="space-y-2 border border-slate-200 rounded-lg p-4 bg-slate-50">
            <div className="flex items-center justify-between">
              <label className="block text-sm font-semibold text-slate-800">Windows 10/11 (32-Bit)</label>
              {adminUser.isServerAdmin && (
                <div className="flex items-center gap-2">
                  <input type="file" ref={x86FileRef} className="hidden" accept=".exe" onChange={e => handleUpload('x86', e)} />
                  <button onClick={() => x86FileRef.current?.click()} disabled={uploadingArch === 'x86'} className="text-xs px-3 py-1.5 bg-white border border-slate-300 text-slate-700 font-semibold rounded hover:bg-slate-100 transition-colors flex items-center gap-1">
                    <Upload size={14} /> {uploadingArch === 'x86' ? 'Uploading...' : 'Upload Binary'}
                  </button>
                </div>
              )}
            </div>
            <div className="flex gap-2">
              <input type="text" readOnly value={winX86Uri} className="flex-1 bg-white border border-slate-300 rounded-md px-3 py-2 text-sm text-slate-600 font-mono outline-none" />
              <button onClick={() => handleCopy(winX86Uri, 'win86-uri')} className="px-4 py-2 bg-sky-600 hover:bg-sky-700 text-white rounded-md transition-colors flex items-center justify-center min-w-[48px]">
                {copiedId === 'win86-uri' ? <Check size={18} /> : <Clipboard size={18} />}
              </button>
            </div>
          </div>
        </div>
      </div>
    </div>
  );
}



