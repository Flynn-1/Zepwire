/* Legacy lint rules disabled for legacy code (pragmatic scoping) */
/* eslint-disable @typescript-eslint/no-explicit-any */
/* eslint-disable react-hooks/immutability */
/* eslint-disable react-hooks/exhaustive-deps */

import { useState, useEffect, useRef } from 'react';
import { Terminal, Calendar, Filter, Trash2, Download, RefreshCw, ShieldAlert, FileText, Copy, Check } from 'lucide-react';
import { api } from '../lib/api';
import CustomSelect from './CustomSelect';

const LOG_LEVELS = [
  'Trace',
  'Debug',
  'Information',
  'Warning',
  'Error',
  'Critical',
  'None'
];

export default function ServerLogsView() {
  const [logs, setLogs] = useState<string[]>([]);
  const [logLevel, setLogLevel] = useState<string>('');
  const [messageFilter, setMessageFilter] = useState<string>('');
  const [copied, setCopied] = useState<boolean>(false);
  
  // Date states (formatted as YYYY-MM-DD for date inputs)
  const getFormattedDate = (d: Date) => {
    const year = d.getFullYear();
    const month = String(d.getMonth() + 1).padStart(2, '0');
    const day = String(d.getDate()).padStart(2, '0');
    return `${year}-${month}-${day}`;
  };

  const [fromDate, setFromDate] = useState<string>(() => {
    const d = new Date();
    d.setDate(d.getDate() - 1);
    return getFormattedDate(d);
  });
  const [toDate, setToDate] = useState<string>(() => getFormattedDate(new Date()));

  const [isLoading, setIsLoading] = useState<boolean>(false);
  const [error, setError] = useState<string | null>(null);
  const [showClearConfirm, setShowClearConfirm] = useState<boolean>(false);
  
  const terminalEndRef = useRef<HTMLDivElement>(null);

  useEffect(() => {
    fetchLogs();
  }, [logLevel, fromDate, toDate]);

  // Debounce filter input
  useEffect(() => {
    const delay = setTimeout(() => {
      fetchLogs();
    }, 800);
    return () => clearTimeout(delay);
  }, [messageFilter]);

  const fetchLogs = async () => {
    try {
      setIsLoading(true);
      // Map inputs to ISO string for backend based on local timezone
      const fromISO = new Date(fromDate + 'T00:00:00').toISOString();
      const toISO = new Date(toDate + 'T23:59:59').toISOString();

      const logLines = await api.queryServerLogs(fromISO, toISO, messageFilter || undefined, logLevel || undefined);
      setLogs(logLines || []);
    } catch (err: any) {
      setError(err.message || 'Failed to fetch server logs');
    } finally {
      setIsLoading(false);
    }
  };

  const handleClearLogs = async () => {
    try {
      setIsLoading(true);
      await api.clearServerLogs();
      setShowClearConfirm(false);
      fetchLogs();
    } catch (err: any) {
      setError(err.message || 'Failed to clear logs');
    } finally {
      setIsLoading(false);
    }
  };

  const handleCopyLogs = () => {
    if (logs.length === 0) return;
    navigator.clipboard.writeText(logs.join('\n'));
    setCopied(true);
    setTimeout(() => setCopied(false), 2000);
  };

  // Scroll to bottom helper
  useEffect(() => {
    if (terminalEndRef.current) {
      terminalEndRef.current.scrollIntoView({ behavior: 'smooth' });
    }
  }, [logs]);

  return (
    <div className="w-full space-y-6">
      {/* Header */}
      <div className="flex flex-col sm:flex-row sm:items-center justify-between gap-4 pb-2">
        <div>
          <h2 className="font-sans text-2xl font-bold tracking-tight flex items-center gap-2" style={{ color: 'var(--text-primary)' }}>
            <Terminal size={26} className="text-sky-500" />
            <span>Server Logs</span>
          </h2>
          <p className="font-sans text-xs mt-1" style={{ color: 'var(--text-muted)' }}>
            Query, download, and manage real-time system logs.
          </p>
        </div>

        <div className="flex items-center gap-2 flex-wrap">
          <button
            onClick={() => setShowClearConfirm(true)}
            className="h-9 px-3.5 flex items-center gap-2 bg-rose-600 hover:bg-rose-500 text-white font-sans text-xs font-semibold rounded-lg transition-colors shadow-xs cursor-pointer"
            type="button"
          >
            <Trash2 size={15} />
            <span>Delete Logs</span>
          </button>
          
          <a
            href="/api/ServerLogs/Download"
            target="_blank"
            rel="noopener noreferrer"
            className="h-9 px-3.5 flex items-center gap-2 font-sans text-xs font-semibold rounded-lg transition-all shadow-xs"
            style={{ backgroundColor: 'var(--accent)', color: 'var(--accent-fg)' }}
          >
            <Download size={15} />
            <span>Download Logs</span>
          </a>

          <a
            href="/api/ScriptResults"
            target="_blank"
            rel="noopener noreferrer"
            className="h-9 px-3.5 flex items-center gap-2 font-sans text-xs font-semibold rounded-lg transition-all shadow-xs"
            style={{ backgroundColor: 'var(--accent)', color: 'var(--accent-fg)' }}
          >
            <FileText size={15} />
            <span>Download Script History</span>
          </a>
        </div>
      </div>

      {/* Filters Card */}
      <div 
        className="rounded-xl p-4 shadow-xs grid grid-cols-1 sm:grid-cols-2 md:grid-cols-4 gap-4"
        style={{ backgroundColor: 'var(--bg-surface)', border: '1px solid var(--border)' }}
      >
        <div className="space-y-1">
          <label className="block text-[10px] font-bold font-mono uppercase flex items-center gap-1" style={{ color: 'var(--text-muted)' }}>
            <Filter size={12} />
            <span>Log Level</span>
          </label>
          <CustomSelect
            value={logLevel}
            options={[
              { value: '', label: 'All Levels' },
              ...LOG_LEVELS.map(level => ({ value: level, label: level }))
            ]}
            onChange={val => setLogLevel(val)}
          />
        </div>

        <div className="space-y-1">
          <label className="block text-[10px] font-bold font-mono uppercase flex items-center gap-1" style={{ color: 'var(--text-muted)' }}>
            <Filter size={12} />
            <span>Message Filter</span>
          </label>
          <input
            type="text"
            placeholder="Search log messages..."
            className="w-full rounded-lg px-3 py-2 text-xs outline-none transition-colors"
            style={{ 
              backgroundColor: 'var(--input-bg, var(--bg-app))', 
              border: '1px solid var(--border)',
              color: 'var(--text-primary)'
            }}
            value={messageFilter}
            onChange={(e) => setMessageFilter(e.target.value)}
          />
        </div>

        <div className="space-y-1">
          <label className="block text-[10px] font-bold font-mono uppercase flex items-center gap-1" style={{ color: 'var(--text-muted)' }}>
            <Calendar size={12} />
            <span>From Date</span>
          </label>
          <input
            type="date"
            className="w-full rounded-lg px-3 py-2 text-xs outline-none transition-colors"
            style={{ 
              backgroundColor: 'var(--input-bg, var(--bg-app))', 
              border: '1px solid var(--border)',
              color: 'var(--text-primary)'
            }}
            value={fromDate}
            onChange={(e) => setFromDate(e.target.value)}
          />
        </div>

        <div className="space-y-1">
          <label className="block text-[10px] font-bold font-mono uppercase flex items-center gap-1" style={{ color: 'var(--text-muted)' }}>
            <Calendar size={12} />
            <span>To Date</span>
          </label>
          <input
            type="date"
            className="w-full rounded-lg px-3 py-2 text-xs outline-none transition-colors"
            style={{ 
              backgroundColor: 'var(--input-bg, var(--bg-app))', 
              border: '1px solid var(--border)',
              color: 'var(--text-primary)'
            }}
            value={toDate}
            onChange={(e) => setToDate(e.target.value)}
          />
        </div>
      </div>

      {/* Logs Terminal Panel */}
      <div 
        className="rounded-xl shadow-2xl relative flex flex-col h-[540px] overflow-hidden"
        style={{ backgroundColor: '#090b10', border: '1px solid #1e293b' }}
      >
        {/* Terminal Toolbar */}
        <div 
          className="px-4 py-2.5 flex justify-between items-center shrink-0"
          style={{ backgroundColor: '#0f131c', borderBottom: '1px solid #1e293b' }}
        >
          <div className="flex items-center gap-2">
            <span className="w-3 h-3 rounded-full bg-rose-500 inline-block shadow-xs"></span>
            <span className="w-3 h-3 rounded-full bg-amber-500 inline-block shadow-xs"></span>
            <span className="w-3 h-3 rounded-full bg-emerald-500 inline-block shadow-xs"></span>
            <span className="font-mono text-xs text-slate-300 font-semibold ml-2">server_logs.log</span>
            <span className="text-[10px] font-mono px-2 py-0.5 rounded bg-slate-800 text-slate-400 border border-slate-700">
              {logs.length} {logs.length === 1 ? 'entry' : 'entries'}
            </span>
          </div>

          <div className="flex items-center gap-3">
            {isLoading && (
              <div className="flex items-center gap-1.5 text-xs text-sky-400 font-mono">
                <RefreshCw size={13} className="animate-spin" />
                <span>Polling...</span>
              </div>
            )}

            <button
              type="button"
              onClick={handleCopyLogs}
              disabled={logs.length === 0}
              className="flex items-center gap-1.5 text-xs text-slate-400 hover:text-slate-200 transition-colors px-2.5 py-1 rounded bg-slate-800/60 hover:bg-slate-800 border border-slate-700/60 font-mono cursor-pointer disabled:opacity-40"
            >
              {copied ? <Check size={12} className="text-emerald-400" /> : <Copy size={12} />}
              <span>{copied ? 'Copied' : 'Copy All'}</span>
            </button>
          </div>
        </div>

        {/* Scrollable Logs Output Screen */}
        <div 
          className="flex-1 overflow-y-auto p-4 font-mono text-[12px] leading-relaxed custom-scrollbar select-text"
          style={{ backgroundColor: '#090b10', color: '#cbd5e1' }}
        >
          {logs.length === 0 ? (
            <div className="text-center py-24 text-slate-500 font-mono text-xs">
              &gt; No server logs matched the selected criteria.
            </div>
          ) : (
            <div className="space-y-1">
              {logs.map((line, idx) => {
                const isErr = line.includes('[ERR]') || line.includes('[Error]') || line.includes('Exception') || line.includes('FATAL');
                const isWrn = line.includes('[WRN]') || line.includes('[Warning]');
                const isInf = line.includes('[INF]') || line.includes('[Information]');

                return (
                  <div 
                    key={idx} 
                    className={`rounded px-2 py-0.5 transition-colors whitespace-pre-wrap ${
                      isErr 
                        ? 'text-rose-400 bg-rose-950/20 hover:bg-rose-950/40' 
                        : isWrn 
                        ? 'text-amber-300 hover:bg-amber-950/20' 
                        : isInf 
                        ? 'text-slate-200 hover:bg-slate-800/40' 
                        : 'text-slate-400 hover:bg-slate-800/30'
                    }`}
                  >
                    {line}
                  </div>
                );
              })}
              <div ref={terminalEndRef} />
            </div>
          )}
        </div>
      </div>

      {/* Global Error Message Modal */}
      {error && (
        <div className="fixed inset-0 bg-slate-950/60 backdrop-blur-xs z-50 flex items-center justify-center p-4">
          <div 
            className="rounded-xl shadow-2xl max-w-sm w-full p-6 text-center space-y-4 animate-in zoom-in-95 duration-200"
            style={{ backgroundColor: 'var(--bg-surface)', border: '1px solid var(--border)' }}
          >
            <div className="w-12 h-12 rounded-full bg-rose-500/10 text-rose-500 flex items-center justify-center mx-auto">
              <ShieldAlert size={24} />
            </div>
            <div>
              <h4 className="text-base font-bold" style={{ color: 'var(--text-primary)' }}>Notice</h4>
              <p className="text-xs mt-1" style={{ color: 'var(--text-muted)' }}>{error}</p>
            </div>
            <div className="pt-2">
              <button
                type="button"
                onClick={() => setError(null)}
                className="w-full py-2 bg-sky-600 hover:bg-sky-500 text-white rounded-lg text-xs font-bold transition-colors cursor-pointer"
              >
                Dismiss
              </button>
            </div>
          </div>
        </div>
      )}

      {/* Clear Confirmation Modal */}
      {showClearConfirm && (
        <div className="fixed inset-0 bg-slate-950/60 backdrop-blur-xs z-50 flex items-center justify-center p-4">
          <div 
            className="rounded-xl shadow-2xl max-w-sm w-full p-5 space-y-4 animate-in zoom-in-95 duration-200"
            style={{ backgroundColor: 'var(--bg-surface)', border: '1px solid var(--border)' }}
          >
            <h4 className="text-sm font-bold" style={{ color: 'var(--text-primary)' }}>Delete Server Logs</h4>
            <p className="text-xs" style={{ color: 'var(--text-muted)' }}>
              Are you sure you want to delete all historical logs? Today's logs will be retained for safety. This action is irreversible.
            </p>
            <div className="flex justify-end gap-2.5 pt-2">
              <button
                type="button"
                onClick={() => setShowClearConfirm(false)}
                className="px-3.5 py-1.5 rounded-lg text-xs font-semibold transition-colors cursor-pointer"
                style={{ 
                  backgroundColor: 'var(--bg-app)', 
                  border: '1px solid var(--border)',
                  color: 'var(--text-primary)'
                }}
              >
                Cancel
              </button>
              <button
                type="button"
                onClick={handleClearLogs}
                className="px-3.5 py-1.5 bg-rose-600 text-white rounded-lg text-xs font-bold hover:bg-rose-500 transition-colors cursor-pointer"
              >
                Delete Logs
              </button>
            </div>
          </div>
        </div>
      )}
    </div>
  );
}
