/* Legacy lint rules disabled for legacy code (pragmatic scoping) */
/* eslint-disable @typescript-eslint/no-explicit-any */
/* eslint-disable react-hooks/exhaustive-deps */
/* eslint-disable react-hooks/immutability */
/* eslint-disable @typescript-eslint/no-unused-vars */

import React, { useState, useEffect, useRef } from 'react';
import {
  Monitor, Loader2, CheckCircle2, AlertCircle, MessageSquare,
  Upload, Download, Paperclip, Send, Clipboard, RefreshCw, UserCheck
} from 'lucide-react';

interface PublicShareViewProps {
  assetId: string;
}

interface ChatMessage {
  id: string;
  sender: string;
  text: string;
  timestamp: string;
  file?: {
    id: string;
    name: string;
    size: number;
    url: string;
  };
}

interface FileTransferState {
  id: string;
  name: string;
  size: number;
  progress: number;
  direction: 'in' | 'out';
}

import { ICE_SERVERS } from '../lib/config';
import { sanitizeDownloadFileName } from '../lib/viewer-engine/FileTransferService';

const MAX_WEBRTC_FILE_BYTES = 25 * 1024 * 1024;
const MAX_WEBRTC_CHUNKS = 2048;

export default function PublicShareView({ assetId }: PublicShareViewProps) {
  const [status, setStatus] = useState<string>('Ready to Share');
  const [errorMsg, setErrorMsg] = useState<string>('');
  const [sharing, setSharing] = useState<boolean>(false);
  const [quality, setQuality] = useState<'high' | 'medium' | 'low'>('high');

  // Interactive States
  const [messages, setMessages] = useState<ChatMessage[]>([]);
  const [chatInput, setChatInput] = useState('');
  const [showChat, setShowChat] = useState(true);
  const [technicianPresent, setTechnicianPresent] = useState(false);
  const [fileTransfer, setFileTransfer] = useState<FileTransferState | null>(null);

  // Floating Technician Cursor (View-Only Pointer)
  const [remoteCursor, setRemoteCursor] = useState<{ x: number; y: number } | null>(null);

  const localStreamRef = useRef<MediaStream | null>(null);
  const pcRef = useRef<RTCPeerConnection | null>(null);
  const pollIntervalRef = useRef<number | null>(null);
  const dcRef = useRef<RTCDataChannel | null>(null);
  const canvasRef = useRef<HTMLCanvasElement | null>(null);
  const drawingHistoryRef = useRef<{ x: number; y: number; color: string; size: number; isNew: boolean }[]>([]);

  // File Transfer Ref
  const fileChunksBufferRef = useRef<Map<string, { name: string; size: number; mimeType: string; chunks: string[]; total: number }>>(new Map());
  const reconnectAttemptsRef = useRef<number>(0);
  const MAX_RECONNECT_ATTEMPTS = 5;

  const changeQuality = async (newQuality: 'high' | 'medium' | 'low') => {
    setQuality(newQuality);
    if (localStreamRef.current) {
      const videoTrack = localStreamRef.current.getVideoTracks()[0];
      if (videoTrack) {
        let constraints;
        if (newQuality === 'medium') {
          constraints = { width: { max: 1280 }, height: { max: 720 }, frameRate: { max: 15 } };
        } else if (newQuality === 'low') {
          constraints = { width: { max: 854 }, height: { max: 480 }, frameRate: { max: 10 } };
        } else {
          constraints = { width: { max: 1920 }, height: { max: 1080 }, frameRate: { max: 30 } };
        }
        try {
          await videoTrack.applyConstraints(constraints);
          setStatus(`Quality adjusted to ${newQuality.toUpperCase()} (by Technician)`);
        } catch (err) {
          console.error('Failed to apply video constraints:', err);
        }
      }
    }
  };

  useEffect(() => {
    return () => {
      stopSession();
    };
  }, []);

  const sendDataMessage = (msg: any) => {
    if (dcRef.current && dcRef.current.readyState === 'open') {
      dcRef.current.send(JSON.stringify(msg));
    }
  };

  const stopSession = () => {
    if (pollIntervalRef.current) {
      clearInterval(pollIntervalRef.current);
      pollIntervalRef.current = null;
    }
    if (dcRef.current) {
      dcRef.current.close();
      dcRef.current = null;
    }
    if (localStreamRef.current) {
      localStreamRef.current.getTracks().forEach(track => track.stop());
      localStreamRef.current = null;
    }
    if (pcRef.current) {
      pcRef.current.close();
      pcRef.current = null;
    }
    fetch(`/api/RtcSignal/${encodeURIComponent(assetId)}`, {
      method: 'DELETE',
      credentials: 'include',
      headers: { 'X-Requested-With': 'XMLHttpRequest' }
    }).catch(() => { });
    setSharing(false);
    setStatus('Ready to Share');
    setTechnicianPresent(false);
    setRemoteCursor(null);
  };

  const createPeerConnection = () => {
    const pc = new RTCPeerConnection({
      iceServers: ICE_SERVERS
    });

    pc.oniceconnectionstatechange = () => {
      if (pc.iceConnectionState === 'disconnected' || pc.iceConnectionState === 'failed' || pc.iceConnectionState === 'closed') {
        if (pcRef.current === pc) {
          handleDisconnectAndReconnect();
        }
      }
    };

    return pc;
  };

  function handleDisconnectAndReconnect() {
    if (pcRef.current) {
      pcRef.current.close();
      pcRef.current = null;
    }

    const attempt = reconnectAttemptsRef.current + 1;
    reconnectAttemptsRef.current = attempt;

    if (attempt > MAX_RECONNECT_ATTEMPTS) {
      setStatus('Could not reconnect. Please refresh the page to start a new session.');
      setSharing(false);
      return;
    }

    // Exponential back-off: 3s, 6s, 12s, 24s, 48s
    const delayMs = Math.min(3000 * Math.pow(2, attempt - 1), 48000);
    setStatus(`IT Support disconnected. Re-establishing in ${Math.round(delayMs / 1000)}s... (attempt ${attempt}/${MAX_RECONNECT_ATTEMPTS})`);

    setTimeout(() => {
      reestablishOffer();
    }, delayMs);
  }

  const setupDataChannel = (dc: RTCDataChannel) => {
    dc.onopen = () => {
      dc.send(JSON.stringify({ type: 'presence', name: 'Presenter', active: true }));
      setTechnicianPresent(true);
    };
    dc.onclose = () => {
      setTechnicianPresent(false);
      setRemoteCursor(null);
    };
    dc.onmessage = (event) => {
      try {
        const data = JSON.parse(event.data);
        handleIncomingMessage(data);
      } catch (e) {
        console.error('Data channel error:', e);
      }
    };
  };

  const handleIncomingMessage = (data: any) => {
    switch (data.type) {
      case 'presence':
        setTechnicianPresent(data.active);
        break;
      case 'changeQuality':
        changeQuality(data.quality);
        break;
      case 'chat':
        setMessages(prev => [...prev, {
          id: Math.random().toString(),
          sender: data.sender || 'Technician',
          text: data.text,
          timestamp: new Date().toLocaleTimeString([], { hour: '2-digit', minute: '2-digit' })
        }]);
        break;
      case 'draw-point':
        drawRemotePoint(data);
        break;
      case 'clear-draw':
        clearLocalCanvas();
        break;
      case 'cursor':
        setRemoteCursor({ x: data.x, y: data.y });
        break;
      case 'request-monitor-switch':
        triggerMonitorSwitchRequest();
        break;
      case 'clipboard':
        setMessages(prev => [...prev, {
          id: Math.random().toString(),
          sender: 'System',
          text: `[Clipboard Shared]: "${data.text.slice(0, 150)}${data.text.length > 150 ? '...' : ''}"`,
          timestamp: new Date().toLocaleTimeString([], { hour: '2-digit', minute: '2-digit' }),
          file: {
            id: 'clip-' + Date.now(),
            name: 'Copy Clipboard Content',
            size: data.text.length,
            url: `data:text/plain;charset=utf-8,${encodeURIComponent(data.text)}`
          }
        }]);
        break;
      case 'request-clipboard':
        if (window.confirm('Technician requested access to read your clipboard. Allow once?')) {
          navigator.clipboard.readText().then(text => {
            sendDataMessage({ type: 'clipboard', text });
          }).catch(() => {
            sendDataMessage({ type: 'chat', text: '[System] Clipboard access denied by Presenter.', sender: 'System' });
          });
        } else {
          sendDataMessage({ type: 'chat', text: '[System] Clipboard access declined by Presenter.', sender: 'System' });
        }
        break;
      case 'file-meta': {
        const declaredSize = Number(data.size);
        const totalChunks = Math.ceil(declaredSize / 16384);
        if (!Number.isFinite(declaredSize) || declaredSize < 0 || declaredSize > MAX_WEBRTC_FILE_BYTES || totalChunks > MAX_WEBRTC_CHUNKS) {
          setMessages(prev => [...prev, {
            id: Math.random().toString(),
            sender: 'System',
            text: `Blocked incoming file exceeding ${MAX_WEBRTC_FILE_BYTES / (1024 * 1024)} MB safety limit.`,
            timestamp: new Date().toLocaleTimeString([], { hour: '2-digit', minute: '2-digit' })
          }]);
          break;
        }
        const safeName = sanitizeDownloadFileName(data.name);
        fileChunksBufferRef.current.set(data.id, {
          name: safeName,
          size: declaredSize,
          mimeType: typeof data.mimeType === 'string' && data.mimeType ? data.mimeType : 'application/octet-stream',
          chunks: [],
          total: Math.max(1, totalChunks)
        });
        setFileTransfer({
          id: data.id,
          name: safeName,
          size: declaredSize,
          progress: 0,
          direction: 'in'
        });
        break;
      }
      case 'file-chunk': {
        const fileSession = fileChunksBufferRef.current.get(data.id);
        if (fileSession && Number.isInteger(data.index) && data.index >= 0 && data.index < fileSession.total && typeof data.chunk === 'string') {
          fileSession.chunks[data.index] = data.chunk;
          const currentProgress = Math.round((fileSession.chunks.filter(Boolean).length / fileSession.total) * 100);
          setFileTransfer(prev => prev && prev.id === data.id ? { ...prev, progress: currentProgress } : prev);

          if (fileSession.chunks.filter(Boolean).length === fileSession.total) {
            const assembledBase64 = fileSession.chunks.join('');
            const byteCharacters = atob(assembledBase64);
            const byteNumbers = new Array(byteCharacters.length);
            for (let i = 0; i < byteCharacters.length; i++) {
              byteNumbers[i] = byteCharacters.charCodeAt(i);
            }
            const byteArray = new Uint8Array(byteNumbers);
            const blob = new Blob([byteArray], { type: 'application/octet-stream' });
            const fileUrl = URL.createObjectURL(blob);

            setMessages(prev => [...prev, {
              id: Math.random().toString(),
              sender: 'Technician',
              text: `Shared a file: ${fileSession.name}`,
              timestamp: new Date().toLocaleTimeString([], { hour: '2-digit', minute: '2-digit' }),
              file: {
                id: data.id,
                name: fileSession.name,
                size: fileSession.size,
                url: fileUrl
              }
            }]);
            setFileTransfer(null);
            fileChunksBufferRef.current.delete(data.id);
          }
        }
        break;
      }
    };

    // Switch Monitor / Select Screen Action
    function triggerMonitorSwitchRequest() {
      setStatus('Technician requested a screen switch...');
      switchMonitor();
    }

    const switchMonitor = async () => {
      try {
        const stream = await navigator.mediaDevices.getDisplayMedia({
          video: true,
          audio: false
        });

        const newVideoTrack = stream.getVideoTracks()[0];
        if (newVideoTrack && pcRef.current) {
          const senders = pcRef.current.getSenders();
          const videoSender = senders.find(sender => sender.track && sender.track.kind === 'video');
          if (videoSender) {
            await videoSender.replaceTrack(newVideoTrack);
            if (localStreamRef.current) {
              localStreamRef.current.getVideoTracks().forEach(track => track.stop());
            }
            localStreamRef.current = stream;
            setStatus('Shared screen/monitor switched successfully.');
            newVideoTrack.onended = () => {
              stopSession();
            };
          }
        }
      } catch (err: any) {
        setErrorMsg('Failed to switch screen source: ' + err.message);
      }
    };

    // Clipboard sync functions
    const pushClipboardToTechnician = () => {
      navigator.clipboard.readText().then(text => {
        sendDataMessage({ type: 'clipboard', text });
        setMessages(prev => [...prev, {
          id: Math.random().toString(),
          sender: 'System',
          text: `[Sent Clipboard]: "${text.slice(0, 150)}${text.length > 150 ? '...' : ''}"`,
          timestamp: new Date().toLocaleTimeString([], { hour: '2-digit', minute: '2-digit' })
        }]);
      }).catch(() => {
        setErrorMsg('Failed to read local clipboard.');
      });
    };

    const requestTechnicianClipboard = () => {
      sendDataMessage({ type: 'request-clipboard' });
    };

    // Drawing overlay canvas operations
    function clearLocalCanvas() {
      const canvas = canvasRef.current;
      if (canvas) {
        const ctx = canvas.getContext('2d');
        if (ctx) {
          ctx.clearRect(0, 0, canvas.width, canvas.height);
        }
      }
      drawingHistoryRef.current = [];
    }

    function drawRemotePoint(pt: any) {
      const canvas = canvasRef.current;
      if (!canvas) return;
      const ctx = canvas.getContext('2d');
      if (!ctx) return;

      const x = pt.x * canvas.width;
      const y = pt.y * canvas.height;

      ctx.strokeStyle = pt.color;
      ctx.lineWidth = pt.size;
      ctx.lineCap = 'round';
      ctx.lineJoin = 'round';

      if (pt.isNew) {
        ctx.beginPath();
        ctx.moveTo(x, y);
      } else {
        const lastPt = drawingHistoryRef.current[drawingHistoryRef.current.length - 1];
        if (lastPt) {
          ctx.beginPath();
          ctx.moveTo(lastPt.x * canvas.width, lastPt.y * canvas.height);
          ctx.lineTo(x, y);
          ctx.stroke();
        }
      }
      drawingHistoryRef.current.push(pt);
    };

    async function reestablishOffer() {
      if (!localStreamRef.current) return;
      try {
        const pc = createPeerConnection();
        pcRef.current = pc;
        localStreamRef.current.getTracks().forEach(track => pc.addTrack(track, localStreamRef.current!));

        const dc = pc.createDataChannel("qualityControl");
        setupDataChannel(dc);
        dcRef.current = dc;

        const offer = await pc.createOffer();
        await pc.setLocalDescription(offer);

        pc.onicecandidate = (event) => {
          if (!event.candidate) {
            setStatus('Awaiting connection from IT Support...');
            fetch(`/api/RtcSignal/${encodeURIComponent(assetId)}`, {
              method: 'POST',
              credentials: 'include',
              headers: { 'Content-Type': 'application/json', 'X-Requested-With': 'XMLHttpRequest' },
              body: JSON.stringify({ role: 'presenter', sdp: pc.localDescription })
            }).then(() => {
              startPollingForAnswer();
            }).catch(() => { });
          }
        };
      } catch (err) {
        console.error('Failed to re-establish WebRTC offer:', err);
      }
    }

    const startSharing = async () => {
      setErrorMsg('');
      setStatus('Requesting screen capture...');

      let videoConstraints;
      if (quality === 'medium') {
        videoConstraints = { width: { max: 1280 }, height: { max: 720 }, frameRate: { max: 15 } };
      } else if (quality === 'low') {
        videoConstraints = { width: { max: 854 }, height: { max: 480 }, frameRate: { max: 10 } };
      } else {
        videoConstraints = { width: { max: 1920 }, height: { max: 1080 }, frameRate: { max: 30 } };
      }

      try {
        const stream = await navigator.mediaDevices.getDisplayMedia({
          video: videoConstraints,
          audio: false
        });

        localStreamRef.current = stream;
        setSharing(true);

        stream.getVideoTracks()[0].onended = () => {
          stopSession();
        };

        const pc = createPeerConnection();
        pcRef.current = pc;

        const dc = pc.createDataChannel("qualityControl");
        setupDataChannel(dc);
        dcRef.current = dc;

        stream.getTracks().forEach(track => pc.addTrack(track, stream));

        const offer = await pc.createOffer();
        await pc.setLocalDescription(offer);

        setStatus('Gathering network paths...');

        pc.onicecandidate = (event) => {
          if (!event.candidate) {
            setStatus('Awaiting connection from IT Support...');

            fetch(`/api/RtcSignal/${encodeURIComponent(assetId)}`, {
              method: 'POST',
              credentials: 'include',
              headers: { 'Content-Type': 'application/json', 'X-Requested-With': 'XMLHttpRequest' },
              body: JSON.stringify({ role: 'presenter', sdp: pc.localDescription })
            }).then(() => {
              startPollingForAnswer();
            }).catch(err => {
              setErrorMsg('Failed to upload screen share offer.');
            });
          }
        };

      } catch (err: any) {
        setErrorMsg(err.message || 'Failed to capture screen.');
        setSharing(false);
        setStatus('Ready to Share');
      }
    };

    const startPollingForAnswer = () => {
      if (pollIntervalRef.current) clearInterval(pollIntervalRef.current);
      pollIntervalRef.current = window.setInterval(async () => {
        try {
          const res = await fetch(`/api/RtcSignal/${encodeURIComponent(assetId)}`, {
            credentials: 'include',
            headers: { 'X-Requested-With': 'XMLHttpRequest' }
          });
          const signal = await res.json();

          if (signal && signal.role === 'viewer' && signal.sdp) {
            clearInterval(pollIntervalRef.current!);
            pollIntervalRef.current = null;

            if (pcRef.current) {
              await pcRef.current.setRemoteDescription(new RTCSessionDescription(signal.sdp));
              setStatus('IT Support is now viewing your screen.');
            }
          }
        } catch (err) {
          console.error('Error polling for answer:', err);
        }
      }, 2000);
    };

    // Chat message sending
    const handleSendMessage = (e: React.FormEvent) => {
      e.preventDefault();
      if (!chatInput.trim()) return;

      const newMessage: ChatMessage = {
        id: Math.random().toString(),
        sender: 'Presenter',
        text: chatInput,
        timestamp: new Date().toLocaleTimeString([], { hour: '2-digit', minute: '2-digit' })
      };

      setMessages(prev => [...prev, newMessage]);
      sendDataMessage({ type: 'chat', text: chatInput, sender: 'Presenter' });
      setChatInput('');
    };

    // File Transfer Sender
    const handleSendFile = (e: React.ChangeEvent<HTMLInputElement>) => {
      const file = e.target.files?.[0];
      if (!file) return;

      const reader = new FileReader();
      reader.onload = () => {
        const arrayBuffer = reader.result as ArrayBuffer;
        const fileId = Math.random().toString(36).substring(7);

        let binary = '';
        const bytes = new Uint8Array(arrayBuffer);
        for (let i = 0; i < bytes.byteLength; i++) {
          binary += String.fromCharCode(bytes[i]);
        }
        const base64String = btoa(binary);

        sendDataMessage({
          type: 'file-meta',
          id: fileId,
          name: file.name,
          size: file.size,
          mimeType: file.type
        });

        const chunkSize = 16384;
        const totalChunks = Math.ceil(base64String.length / chunkSize);

        setFileTransfer({
          id: fileId,
          name: file.name,
          size: file.size,
          progress: 0,
          direction: 'out'
        });

        let currentChunk = 0;
        const sendNextChunk = () => {
          if (currentChunk < totalChunks) {
            const start = currentChunk * chunkSize;
            const end = Math.min(start + chunkSize, base64String.length);
            const chunk = base64String.substring(start, end);

            sendDataMessage({
              type: 'file-chunk',
              id: fileId,
              chunk,
              index: currentChunk,
              total: totalChunks
            });

            currentChunk++;
            const progress = Math.round((currentChunk / totalChunks) * 100);
            setFileTransfer(prev => prev && prev.id === fileId ? { ...prev, progress } : prev);

            setTimeout(sendNextChunk, 10);
          } else {
            setMessages(prev => [...prev, {
              id: Math.random().toString(),
              sender: 'Presenter',
              text: `Sent a file: ${file.name}`,
              timestamp: new Date().toLocaleTimeString([], { hour: '2-digit', minute: '2-digit' }),
              file: {
                id: fileId,
                name: file.name,
                size: file.size,
                url: URL.createObjectURL(file)
              }
            }]);
            setFileTransfer(null);
          }
        };

        sendNextChunk();
      };
      reader.readAsArrayBuffer(file);
    };

    return (
      <div className="min-h-dvh bg-slate-950 text-white flex flex-col justify-between p-6 select-none font-sans overflow-hidden">

        {/* Top Brand Banner */}
        <header className="flex items-center justify-between shrink-0 mb-4">
          <div className="flex items-center gap-3">
            <div className="w-8 h-8 rounded bg-sky-500 flex items-center justify-center text-white shrink-0">
              <Monitor size={16} />
            </div>
            <div>
              <h1 className="text-sm font-bold tracking-tight">AssetTrack Pro</h1>
              <p className="text-[11px] text-slate-400 font-mono">End User Support Portal</p>
            </div>
          </div>

          {sharing && (
            <div className="flex items-center gap-2 text-xs font-mono bg-slate-900 border border-slate-800 px-3 py-1 rounded-md">
              <span className={`w-2 h-2 rounded-full ${technicianPresent ? 'bg-emerald-500 animate-pulse' : 'bg-amber-500'}`} />
              <span>{technicianPresent ? 'Technician Active' : 'Waiting for Technician'}</span>
            </div>
          )}
        </header>

        {/* Main content grid */}
        <main className="flex-1 flex gap-6 max-w-6xl w-full mx-auto overflow-hidden">

          {/* Left Side: Broadcast share preview with overlays */}
          <div className="flex-1 flex flex-col justify-between bg-slate-900 rounded-2xl border border-slate-800 p-6 shadow-2xl relative overflow-hidden">

            {sharing ? (
              <div className="flex-1 flex flex-col gap-4 overflow-hidden relative">
                <div className="flex-1 bg-slate-950 rounded-xl border border-slate-850 overflow-hidden relative flex items-center justify-center">
                  {/* Local share monitor preview canvas / feedback */}
                  <div className="text-center p-8 space-y-4">
                    <div className="w-16 h-16 rounded-full bg-emerald-500/10 text-emerald-400 flex items-center justify-center mx-auto">
                      <UserCheck size={32} />
                    </div>
                    <h3 className="font-sans text-base font-bold">You are sharing your screen</h3>
                    <p className="text-xs text-slate-400 max-w-xs mx-auto">
                      The IT administrator is actively connected. Any drawing, annotations, or pointers made will show here.
                    </p>
                  </div>

                  {/* Canvas Overlay for remote drawing */}
                  <canvas
                    ref={canvasRef}
                    width={1280}
                    height={720}
                    className="absolute inset-0 w-full h-full object-contain pointer-events-none z-10"
                  />

                  {/* Remote cursor visibility marker */}
                  {remoteCursor && (
                    <div
                      style={{
                        position: 'absolute',
                        left: `${remoteCursor.x * 100}%`,
                        top: `${remoteCursor.y * 100}%`,
                        transform: 'translate(-50%, -50%)',
                        zIndex: 30
                      }}
                      className="pointer-events-none flex flex-col items-center gap-1 transition-transform duration-100"
                    >
                      <div className="w-4 h-4 rounded-full bg-red-500 border border-white animate-pulse" />
                      <span className="bg-red-500 text-[10px] text-white px-1 py-0.5 rounded font-mono font-bold whitespace-nowrap shadow-md">
                        Technician Pointer
                      </span>
                    </div>
                  )}
                </div>

                {/* Status bar details */}
                <div className="flex items-center justify-between text-xs font-mono text-slate-400">
                  <div className="flex items-center gap-2">
                    <span className="w-2.5 h-2.5 rounded-full bg-emerald-500 animate-pulse" />
                    <span>{status}</span>
                  </div>
                  <div className="flex items-center gap-2">
                    <button
                      type="button"
                      onClick={switchMonitor}
                      className="px-2.5 py-1 bg-slate-800 hover:bg-slate-700 text-slate-200 rounded border border-slate-700 flex items-center gap-1.5 cursor-pointer text-xs"
                      title="Change monitor/screen sharing source"
                    >
                      <RefreshCw size={12} />
                      <span>Switch Screen Source</span>
                    </button>

                    <button
                      type="button"
                      onClick={stopSession}
                      className="px-3 py-1 bg-rose-600 hover:bg-rose-500 text-white rounded font-sans cursor-pointer text-xs font-bold transition-colors"
                    >
                      Stop Sharing
                    </button>
                  </div>
                </div>
              </div>
            ) : (
              <div className="flex-1 flex flex-col items-center justify-center space-y-6 max-w-md mx-auto text-center py-12">
                <div className="w-16 h-16 rounded-full bg-sky-500/10 flex items-center justify-center text-sky-400">
                  <Monitor size={32} />
                </div>
                <div className="space-y-2">
                  <h2 className="text-lg font-bold">IT Troubleshooting Screen Share</h2>
                  <p className="text-xs text-slate-400">
                    You are requested to share your screen for asset <span className="font-mono bg-slate-800 px-2 py-0.5 rounded text-white font-bold">{assetId}</span>.
                  </p>
                </div>

                {errorMsg && (
                  <div className="w-full p-3 rounded-lg border border-rose-800 bg-rose-950/50 flex items-center gap-2.5 text-xs text-rose-200 text-left">
                    <AlertCircle size={14} className="text-rose-500 shrink-0" />
                    <p className="flex-1">{errorMsg}</p>
                    <button onClick={() => setErrorMsg('')} className="text-xs hover:text-white font-bold">Dismiss</button>
                  </div>
                )}

                <button
                  type="button"
                  onClick={startSharing}
                  className="w-full py-2.5 bg-sky-500 hover:bg-sky-400 text-white font-bold text-xs rounded-lg transition-colors cursor-pointer"
                >
                  Share My Screen
                </button>

                <div className="w-full border-t border-slate-800 pt-5 text-center space-y-2.5">
                  <p className="font-sans text-[10px] text-slate-400">
                    Has the IT representative requested remote input control?
                  </p>
                  <button
                    type="button"
                    onClick={() => { window.location.href = 'ms-quickassist:'; }}
                    className="inline-flex items-center justify-center gap-2 px-4 py-2 bg-slate-850 hover:bg-slate-800 text-slate-200 text-xs font-semibold rounded-lg transition-colors cursor-pointer border border-slate-700 w-full"
                  >
                    Launch Windows Quick Assist
                  </button>
                </div>
              </div>
            )}

          </div>

          {/* Right Side: P2P Chat log & Clipboard Panel */}
          {sharing && showChat && (
            <div className="w-80 border border-slate-800 flex flex-col bg-slate-900 rounded-2xl shadow-2xl overflow-hidden shrink-0">
              <div className="p-4 border-b border-slate-800 bg-slate-950 flex items-center justify-between">
                <div className="flex items-center gap-2">
                  <MessageSquare size={16} className="text-sky-400" />
                  <span className="font-bold text-xs">Diagnostic Chat</span>
                </div>

                {/* Clipboard actions */}
                <div className="flex gap-1">
                  <button
                    type="button"
                    onClick={pushClipboardToTechnician}
                    className="p-1 hover:bg-slate-800 text-slate-400 hover:text-slate-200 rounded cursor-pointer"
                    title="Push Clipboard to Technician"
                  >
                    <Upload size={13} />
                  </button>
                  <button
                    type="button"
                    onClick={requestTechnicianClipboard}
                    className="p-1 hover:bg-slate-800 text-slate-400 hover:text-slate-200 rounded cursor-pointer"
                    title="Request Technician Clipboard"
                  >
                    <Download size={13} />
                  </button>
                </div>
              </div>

              {/* Message log */}
              <div className="flex-1 overflow-y-auto p-4 space-y-3 scrollbar-thin">
                {messages.length === 0 ? (
                  <div className="text-center py-8 text-slate-500 text-xs font-sans">
                    <p>No messages yet.</p>
                    <p className="mt-1">Use the chat below to message the IT Technician.</p>
                  </div>
                ) : (
                  messages.map((m) => (
                    <div
                      key={m.id}
                      className={`flex flex-col ${m.sender === 'System' ? 'items-center text-center' : m.sender === 'Presenter' ? 'items-end' : 'items-start'}`}
                    >
                      {m.sender !== 'System' && (
                        <span className="text-[10px] text-slate-400 mb-0.5 font-sans">
                          {m.sender} • {m.timestamp}
                        </span>
                      )}
                      <div className={`p-2.5 rounded-lg text-xs max-w-[90%] font-sans ${m.sender === 'System'
                          ? 'bg-slate-800/40 text-slate-400 border border-slate-800/85 font-mono text-[10px] py-1 px-2.5 rounded-md'
                          : m.sender === 'Presenter'
                            ? 'bg-sky-500 text-white rounded-tr-none'
                            : 'bg-slate-800 text-slate-100 rounded-tl-none border border-slate-750'
                        }`}>
                        <p>{m.text}</p>

                        {m.file && (
                          <div className="mt-2 pt-2 border-t border-white/20 flex items-center justify-between gap-4 bg-black/20 p-2 rounded">
                            <span className="font-mono text-[10px] text-sky-200 truncate max-w-[130px]">{m.file.name}</span>
                            <a
                              href={m.file.url}
                              download={m.file.name}
                              className="text-white hover:text-sky-300 flex items-center gap-1 text-[10px] font-bold"
                            >
                              <Download size={11} /> Download
                            </a>
                          </div>
                        )}
                      </div>
                    </div>
                  ))
                )}

                {fileTransfer && (
                  <div className="bg-slate-800 border border-slate-700 rounded-lg p-3 space-y-2">
                    <div className="flex items-center justify-between text-[10px] font-mono text-slate-400">
                      <span className="truncate max-w-[150px]">{fileTransfer.direction === 'in' ? 'Receiving:' : 'Sending:'} {fileTransfer.name}</span>
                      <span>{fileTransfer.progress}%</span>
                    </div>
                    <div className="w-full h-1 bg-slate-900 rounded-full overflow-hidden">
                      <div className="h-full bg-sky-500 transition-[width] duration-100" style={{ width: `${fileTransfer.progress}%` }} />
                    </div>
                  </div>
                )}
              </div>

              {/* Input area */}
              <form onSubmit={handleSendMessage} className="p-3 border-t border-slate-800 bg-slate-950 flex gap-2">
                <label className="p-2 bg-slate-850 hover:bg-slate-800 text-slate-400 hover:text-slate-200 rounded cursor-pointer flex items-center justify-center shrink-0 border border-slate-700">
                  <Paperclip size={14} />
                  <input
                    type="file"
                    onChange={handleSendFile}
                    className="hidden"
                  />
                </label>
                <input
                  type="text"
                  value={chatInput}
                  onChange={(e) => setChatInput(e.target.value)}
                  placeholder="Type a message..."
                  className="flex-1 bg-slate-950 border border-slate-850 rounded px-3 py-1.5 text-xs text-white focus:outline-none focus:border-sky-500"
                />
                <button
                  type="submit"
                  className="p-2 bg-sky-500 hover:bg-sky-400 text-white rounded shrink-0 flex items-center justify-center cursor-pointer"
                >
                  <Send size={14} />
                </button>
              </form>
            </div>
          )}
        </main>

        {/* Footer Info */}
        <footer className="text-center text-[10px] text-slate-500 font-mono shrink-0 mt-4">
          &copy; {new Date().getFullYear()} AssetTrack Pro. Secured via WebRTC browser encryption.
        </footer>

      </div>
    );
  }
}



function reestablishOffer() {
  throw new Error('Function not implemented.');
}

