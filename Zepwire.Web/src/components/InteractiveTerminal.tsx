/* Legacy lint rules disabled for legacy code (pragmatic scoping) */
/* eslint-disable @typescript-eslint/no-explicit-any */
 
 
 
 
 

import React, { useEffect, useRef, useState } from 'react';
import { Terminal } from '@xterm/xterm';
import { FitAddon } from '@xterm/addon-fit';
import '@xterm/xterm/css/xterm.css';
import { api } from '../lib/api';
import { Loader2 } from 'lucide-react';

interface InteractiveTerminalProps {
  deviceId: string;
  shellMode: string;
  signalRConnection: any;
  onClose?: () => void;
  onSessionChange?: (sessionId: string | null) => void;
}

export default function InteractiveTerminal({ deviceId, shellMode, signalRConnection, onSessionChange }: InteractiveTerminalProps) {
  const terminalRef = useRef<HTMLDivElement>(null);
  const xtermRef = useRef<Terminal | null>(null);
  const fitAddonRef = useRef<FitAddon | null>(null);
  const sessionIdRef = useRef<string | null>(null);
  const [isConnected, setIsConnected] = useState(false);

  useEffect(() => {
    if (!terminalRef.current || !signalRConnection) return;

    const computedStyle = getComputedStyle(document.documentElement);
    const bgApp = computedStyle.getPropertyValue('--bg-app').trim() || '#1e1e1e';
    const textPrimary = computedStyle.getPropertyValue('--text-primary').trim() || '#cccccc';
    const accent = computedStyle.getPropertyValue('--accent').trim() || '#38bdf8';

    // Initialize xterm.js
    const term = new Terminal({
      cursorBlink: true,
      theme: {
        background: bgApp,
        foreground: textPrimary,
        cursor: accent,
        selectionBackground: 'rgba(255,255,255,0.2)'
      }
    });
    
    const fitAddon = new FitAddon();
    term.loadAddon(fitAddon);
    
    term.open(terminalRef.current);
    fitAddon.fit();

    xtermRef.current = term;
    fitAddonRef.current = fitAddon;

    // Handle terminal resize
    const resizeObserver = new ResizeObserver(() => {
      if (fitAddonRef.current && sessionIdRef.current) {
        fitAddonRef.current.fit();
        const { cols, rows } = term;
        api.resizeTerminal(signalRConnection, deviceId, sessionIdRef.current, cols, rows);
      }
    });
    resizeObserver.observe(terminalRef.current);

    // Handle user input
    term.onData(data => {
      if (sessionIdRef.current) {
        // base64 encode input data to handle special characters correctly
        const base64Data = btoa(unescape(encodeURIComponent(data)));
        api.sendTerminalInput(signalRConnection, deviceId, sessionIdRef.current, base64Data);
      }
    });

    // Handle incoming data
    const handleDataReceived = (base64Data: string) => {
      try {
        const data = decodeURIComponent(escape(atob(base64Data)));
        term.write(data);
      } catch {
        try {
          term.write(atob(base64Data));
        } catch {
          term.write(base64Data);
        }
      }
    };

    const handleSessionStarted = (sid: string) => {
      sessionIdRef.current = sid;
      setIsConnected(true);
      onSessionChange?.(sid);
      term.focus();
      const { cols, rows } = term;
      api.resizeTerminal(signalRConnection, deviceId, sid, cols, rows);
    };

    const handleSessionEnded = () => {
      term.writeln('\r\n\x1b[31m[Session disconnected]\x1b[0m');
      setIsConnected(false);
      sessionIdRef.current = null;
      onSessionChange?.(null);
    };

    signalRConnection.on("TerminalDataReceived", handleDataReceived);
    signalRConnection.on("TerminalSessionStarted", handleSessionStarted);
    signalRConnection.on("TerminalSessionEnded", handleSessionEnded);

    // Start session
    term.writeln('\x1b[33mConnecting to interactive terminal...\x1b[0m');
    api.startInteractiveTerminal(signalRConnection, deviceId, shellMode);

    return () => {
      resizeObserver.disconnect();
      signalRConnection.off("TerminalDataReceived", handleDataReceived);
      signalRConnection.off("TerminalSessionStarted", handleSessionStarted);
      signalRConnection.off("TerminalSessionEnded", handleSessionEnded);

      if (sessionIdRef.current) {
        api.stopInteractiveTerminal(signalRConnection, deviceId, sessionIdRef.current).catch(() => {});
        sessionIdRef.current = null;
      }
      onSessionChange?.(null);

      term.dispose();
    };
  }, [signalRConnection, deviceId, shellMode]);

  return (
    <div className="flex flex-col h-full bg-[var(--bg-app)] text-[var(--text-primary)] relative overflow-hidden">
      {!isConnected && (
        <div className="absolute top-0 left-0 right-0 p-2 bg-yellow-500/10 text-yellow-500 text-xs flex items-center justify-center gap-2 z-10 border-b border-yellow-500/20 font-medium">
          <Loader2 className="w-3 h-3 animate-spin" />
          Connecting to interactive session...
        </div>
      )}
      <div className="flex-1 w-full overflow-hidden p-2 bg-[var(--bg-app)]" ref={terminalRef} />
    </div>
  );
}



