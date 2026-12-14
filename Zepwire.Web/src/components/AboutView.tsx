import { FileText, Info, MonitorSmartphone } from 'lucide-react';
import { useState, useEffect } from 'react';

export default function AboutView() {
  const [version, setVersion] = useState("Loading...");

  useEffect(() => {
    fetch('/api/SystemInfo/Version')
      .then(res => res.text())
      .then(data => setVersion(data.replace(/^"|"$/g, '').trim()))
      .catch(() => setVersion("Unknown"));
  }, []);

  return (
    <div className="max-w-3xl mx-auto space-y-8">
      <div>
        <h2 className="font-sans text-2xl font-semibold tracking-tight text-[var(--text-primary)]">About Zepwire</h2>
        <p className="font-sans text-xs mt-1 text-[var(--text-muted)]">Information about this remote monitoring and management platform.</p>
      </div>

      <div className="bg-[var(--bg-surface)] p-8 rounded-xl border border-[var(--border)] shadow-sm space-y-6">
        <div className="flex items-start gap-4">
          <div className="p-3 bg-[var(--input-bg)] text-[var(--text-muted)] rounded-lg border border-[var(--border)]">
            <MonitorSmartphone size={24} />
          </div>
          <div>
            <h3 className="font-medium text-sm text-[var(--text-primary)]">Zepwire</h3>
            <p className="text-sm text-[var(--text-muted)] mt-1 leading-relaxed">
              Zepwire is a cloud-hosted Remote Monitoring and Management (RMM) platform for MSPs and IT teams. It combines remote desktop control, endpoint monitoring, script automation, patch and software inventory, and multi-tenant administration in a single product — manage fleets of Windows, macOS, and Linux devices from one web console.
            </p>
          </div>
        </div>

        <div className="flex items-start gap-4">
          <div className="p-3 bg-[var(--input-bg)] text-[var(--text-muted)] rounded-lg border border-[var(--border)]">
            <FileText size={24} />
          </div>
          <div>
            <h3 className="font-medium text-sm text-[var(--text-primary)]">Open-Source Licenses</h3>
            <a href="/credits.html" target="_blank" rel="noreferrer" className="text-sky-500 hover:underline text-sm">
              Credits
            </a>
          </div>
        </div>

        <div className="flex items-start gap-4">
          <div className="p-3 bg-[var(--input-bg)] text-[var(--text-muted)] rounded-lg border border-[var(--border)]">
            <Info size={24} />
          </div>
          <div>
            <h3 className="font-medium text-sm text-[var(--text-primary)]">Version</h3>
            <p className="text-sm text-[var(--text-muted)] font-mono tabular-nums">
              {version}
            </p>
          </div>
        </div>
      </div>
    </div>
  );
}
