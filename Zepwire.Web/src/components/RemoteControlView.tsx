/* Legacy lint rules disabled for legacy code (pragmatic scoping) */

import { useEffect, useState } from 'react';
import { Monitor, ArrowLeft, ExternalLink, ShieldCheck } from 'lucide-react';
import { moveSecretParamsToFragment } from '../lib/urlSecurity';

/**
 * LO-1 · RemoteControlView
 *
 * Dedicated view for interactive remote desktop / remote control sessions.
 * If query parameters (session ID / device ID) are present, it loads the
 * low-latency web viewer engine in an embedded container.
 * If navigated to directly without an active session target, it displays an
 * informative state guiding the user to select a device from Inventory.
 */
export default function RemoteControlView() {
  const [iframeSrc, setIframeSrc] = useState<string | null>(null);
  const [hasValidSession, setHasValidSession] = useState<boolean>(false);

  useEffect(() => {
    const hash = window.location.hash;
    const queryIdx = hash.indexOf('?');
    const queryString = queryIdx !== -1 ? hash.substring(queryIdx + 1) : window.location.search.replace(/^\?/, '');

    // Check if query string contains identifying session parameters
    const params = new URLSearchParams(queryString);
    const hasTarget = params.has('sessionID') || params.has('deviceID') || params.has('mode') || queryString.length > 5;

    if (hasTarget && queryString.trim().length > 0) {
      setHasValidSession(true);
      setIframeSrc(moveSecretParamsToFragment(`/Viewer?${queryString}`));
    } else {
      setHasValidSession(false);
      setIframeSrc(null);
    }
  }, []);

  // Empty state: direct navigation without a device target
  if (!hasValidSession || !iframeSrc) {
    return (
      <div
        className="min-h-dvh flex flex-col items-center justify-center p-6 text-center select-none"
        style={{
          backgroundColor: 'var(--bg-app, #0f172a)',
          color: 'var(--text-primary, #f8fafc)',
          fontFamily: 'Inter, sans-serif',
        }}
      >
        <div
          className="max-w-md w-full p-8 rounded-2xl border shadow-xl flex flex-col items-center"
          style={{
            backgroundColor: 'var(--bg-surface, #1e293b)',
            borderColor: 'var(--border, #334155)',
          }}
        >
          <div
            className="w-16 h-16 rounded-2xl flex items-center justify-center mb-6 shadow-inner"
            style={{
              backgroundColor: 'rgba(99, 102, 241, 0.12)',
              color: '#818cf8',
              border: '1px solid rgba(99, 102, 241, 0.25)',
            }}
          >
            <Monitor size={32} />
          </div>

          <h2 className="text-xl font-bold mb-2" style={{ color: 'var(--text-primary, #f8fafc)' }}>
            No Active Remote Session
          </h2>

          <p className="text-xs leading-relaxed mb-6" style={{ color: 'var(--text-muted, #94a3b8)' }}>
            Direct navigation to Remote Control requires an active device session target.
            Please select an online device from the Inventory and click <strong>Remote Control</strong>.
          </p>

          <div className="flex flex-col sm:flex-row gap-3 w-full">
            <button
              type="button"
              onClick={() => {
                window.location.hash = '#/';
              }}
              className="flex-1 py-2.5 px-4 rounded-xl text-xs font-semibold flex items-center justify-center gap-2 transition-colors cursor-pointer shadow-sm hover:opacity-90"
              style={{
                backgroundColor: '#6366f1',
                color: '#ffffff',
              }}
            >
              <ArrowLeft size={14} />
              Return to Inventory
            </button>
          </div>

          <div
            className="mt-6 pt-4 border-t w-full flex items-center justify-center gap-1.5 text-[11px]"
            style={{
              borderColor: 'var(--border, #334155)',
              color: 'var(--text-muted, #64748b)',
            }}
          >
            <ShieldCheck size={14} className="text-emerald-400" />
            <span>Encrypted WebRTC &amp; WebSocket streaming</span>
          </div>
        </div>
      </div>
    );
  }

  // Active session embedded viewer
  return (
    <div className="fixed inset-0 z-50 flex flex-col bg-black">
      {/* Session Top Bar */}
      <div
        className="h-10 px-4 flex items-center justify-between border-b text-xs select-none"
        style={{
          backgroundColor: '#0a0c0d',
          borderColor: '#1e293b',
          color: '#e2e8f0',
        }}
      >
        <div className="flex items-center gap-3">
          <button
            type="button"
            onClick={() => {
              window.location.hash = '#/';
            }}
            className="flex items-center gap-1 text-slate-400 hover:text-white transition-colors cursor-pointer"
            title="Exit Remote Session"
          >
            <ArrowLeft size={14} />
            <span>Dashboard</span>
          </button>
          <span className="text-slate-600">|</span>
          <span className="font-semibold text-slate-200">Zepwire Remote Session</span>
        </div>

        <div className="flex items-center gap-2">
          <a
            href={iframeSrc}
            target="_blank"
            rel="noopener noreferrer"
            className="flex items-center gap-1 text-slate-400 hover:text-indigo-400 transition-colors"
            title="Open in new window"
          >
            <ExternalLink size={13} />
            <span className="hidden sm:inline">Pop Out</span>
          </a>
        </div>
      </div>

      {/* Embedded Viewer Canvas */}
      <iframe
        src={iframeSrc}
        className="flex-1 w-full h-full border-none bg-black"
        title="Remote Control Session"
        sandbox="allow-scripts allow-same-origin allow-forms allow-downloads allow-modals allow-popups"
        allow="clipboard-read; clipboard-write; fullscreen"
      />
    </div>
  );
}
