import { Code, FileText, Info } from 'lucide-react';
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
        <h2 className="font-sans text-2xl font-bold tracking-tight text-[var(--text-primary)]">About Zepwire</h2>
        <p className="font-sans text-xs mt-1 text-[var(--text-muted)]">Information about this open-source remote control software.</p>
      </div>

      <div className="bg-[var(--bg-surface)] p-8 rounded-xl border border-[var(--border)] shadow-sm space-y-6">
        <div className="flex items-start gap-4">
          <div className="p-3 bg-[var(--input-bg)] text-[var(--text-muted)] rounded-lg border border-[var(--border)]">
            <Code size={24} />
          </div>
          <div>
            <h3 className="font-bold text-sm text-[var(--text-primary)]">Project Repo</h3>
            <a href="https://github.com/flynn-1" target="_blank" rel="noreferrer" className="text-sky-500 hover:underline text-sm">
              https://github.com/flynn-1
            </a>
          </div>
        </div>

        <div className="flex items-start gap-4">
          <div className="p-3 bg-[var(--input-bg)] text-[var(--text-muted)] rounded-lg border border-[var(--border)]">
            <FileText size={24} />
          </div>
          <div>
            <h3 className="font-bold text-sm text-[var(--text-primary)]">Open-Source Licenses</h3>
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
            <h3 className="font-bold text-sm text-[var(--text-primary)]">Version</h3>
            <p className="text-sm text-[var(--text-muted)] font-mono">
              {version}
            </p>
          </div>
        </div>
      </div>
    </div>
  );
}
