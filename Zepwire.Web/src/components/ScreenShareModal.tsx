/* Legacy lint rules disabled for legacy code (pragmatic scoping) */
/* eslint-disable @typescript-eslint/no-explicit-any */
/* eslint-disable react-hooks/exhaustive-deps */
/* eslint-disable react-hooks/immutability */
/* eslint-disable @typescript-eslint/no-unused-vars */

import React, { useState, useEffect, useRef } from 'react';
import {
  X, Play, Video, Monitor, AlertCircle, Loader2, ExternalLink, Maximize,
  MessageSquare, Download, Upload, Paintbrush, Trash2, Paperclip, Copy,
  RefreshCw, Wifi, Send, Clipboard, UserCheck
} from 'lucide-react';

interface ScreenShareModalProps {
  assetId: string;
  onClose: () => void;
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

export default function ScreenShareModal({ assetId, onClose }: ScreenShareModalProps) {
  const [role, setRole] = useState<'select' | 'presenter' | 'viewer'>('select');
  const [status, setStatus] = useState<string>('Ready');
  const [errorMsg, setErrorMsg] = useState<string>('');
  const [quality, setQuality] = useState<'high' | 'medium' | 'low'>('high');

  // Interactive Collaboration States
  const [messages, setMessages] = useState<ChatMessage[]>([]);
  const [chatInput, setChatInput] = useState('');
  const [showChat, setShowChat] = useState(true);
  const [isRecording, setIsRecording] = useState(false);
  const [recordingDuration, setRecordingDuration] = useState(0);

  // Annotations
  const [drawColor, setDrawColor] = useState('#ff3b30');
  const [drawSize, setDrawSize] = useState(3);
  const [isDrawingMode, setIsDrawingMode] = useState(false);

  // Stats/Bandwidth Adaptation
  const [rtt, setRtt] = useState<number | null>(null);
  const [fps, setFps] = useState<number | null>(null);
  const [bitrate, setBitrate] = useState<number | null>(null);

  // File Transfer States
  const [fileTransfer, setFileTransfer] = useState<FileTransferState | null>(null);

  // Presenter presence
  const [presenterPresent, setPresenterPresent] = useState(false);

  const localStreamRef = useRef<MediaStream | null>(null);
  const pcRef = useRef<RTCPeerConnection | null>(null);
  const videoRef = useRef<HTMLVideoElement | null>(null);
  const canvasRef = useRef<HTMLCanvasElement | null>(null);
  const pollIntervalRef = useRef<number | null>(null);
  const dcRef = useRef<RTCDataChannel | null>(null);
  const mediaRecorderRef = useRef<MediaRecorder | null>(null);
  const recordedChunksRef = useRef<Blob[]>([]);
  const recordTimerRef = useRef<number | null>(null);
  const reconnectAttemptsRef = useRef<number>(0);
  const MAX_RECONNECT_ATTEMPTS = 5;
  const statsIntervalRef = useRef<number | null>(null);
  const drawingHistoryRef = useRef<{ x: number; y: number; color: string; size: number; isNew: boolean }[]>([]);

  // Track cursor position to draw on client
  const isMouseDownRef = useRef(false);

  // File transfer chunk buffers
  const fileChunksBufferRef = useRef<Map<string, { name: string; size: number; mimeType: string; chunks: string[]; total: number }>>(new Map());

  const selectQuality = (newQuality: 'high' | 'medium' | 'low') => {
    setQuality(newQuality);
    sendDataMessage({ type: 'changeQuality', quality: newQuality });
  };

  const handleFullScreen = () => {
    if (videoRef.current) {
      if (videoRef.current.requestFullscreen) {
        videoRef.current.requestFullscreen();
      } else if ((videoRef.current as any).webkitRequestFullscreen) {
        (videoRef.current as any).webkitRequestFullscreen();
      } else if ((videoRef.current as any).msRequestFullscreen) {
        (videoRef.current as any).msRequestFullscreen();
      }
    }
  };

  useEffect(() => {
    return () => {
      stopSession();
    };
  }, []);

  // Timer for Recording Duration
  useEffect(() => {
    if (isRecording) {
      recordTimerRef.current = window.setInterval(() => {
        setRecordingDuration(prev => prev + 1);
      }, 1000);
    } else {
      if (recordTimerRef.current) {
        clearInterval(recordTimerRef.current);
        recordTimerRef.current = null;
      }
      setRecordingDuration(0);
    }
    return () => {
      if (recordTimerRef.current) clearInterval(recordTimerRef.current);
    };
  }, [isRecording]);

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
    if (statsIntervalRef.current) {
      clearInterval(statsIntervalRef.current);
      statsIntervalRef.current = null;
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
    if (mediaRecorderRef.current && isRecording) {
      mediaRecorderRef.current.stop();
    }
    fetch(`/api/RtcSignal/${encodeURIComponent(assetId)}`, {
      method: 'DELETE',
      credentials: 'include',
      headers: { 'X-Requested-With': 'XMLHttpRequest' }
    }).catch(() => { });
    setStatus('Stopped');
    setPresenterPresent(false);
  };

  const createPeerConnection = (isPresenterRole: boolean) => {
    const pc = new RTCPeerConnection({
      iceServers: ICE_SERVERS
    });

    if (!isPresenterRole) {
      pc.ondatachannel = (event) => {
        const channel = event.channel;
        if (channel.label === 'qualityControl') {
          dcRef.current = channel;
          setupDataChannel(channel);
        }
      };
    } else {
      const dc = pc.createDataChannel("qualityControl");
      dcRef.current = dc;
      setupDataChannel(dc);
    }

    pc.oniceconnectionstatechange = () => {
      setStatus(`ICE: ${pc.iceConnectionState}`);
      if (pc.iceConnectionState === 'disconnected' || pc.iceConnectionState === 'failed' || pc.iceConnectionState === 'closed') {
        if (pcRef.current === pc) {
          handleDisconnectAndReconnect(isPresenterRole);
        }
      }
    };

    return pc;
  };

  function handleDisconnectAndReconnect(isPresenterRole: boolean) {
    if (pcRef.current) {
      pcRef.current.close();
      pcRef.current = null;
    }
    if (videoRef.current) {
      videoRef.current.srcObject = null;
    }

    const attempt = reconnectAttemptsRef.current + 1;
    reconnectAttemptsRef.current = attempt;

    if (attempt > MAX_RECONNECT_ATTEMPTS) {
      setStatus('Could not reconnect after several attempts. Please refresh the page.');
      setErrorMsg('Connection failed permanently. Please refresh to start a new session.');
      return;
    }

    // Exponential back-off: 3s, 6s, 12s, 24s, 48s
    const delayMs = Math.min(3000 * Math.pow(2, attempt - 1), 48000);
    setStatus(`Connection lost. Reconnecting in ${Math.round(delayMs / 1000)}s... (attempt ${attempt}/${MAX_RECONNECT_ATTEMPTS})`);

    setTimeout(() => {
      if (isPresenterRole) {
        reestablishPresenterOffer();
      } else {
        startViewing();
      }
    }, delayMs);
  }

  const setupDataChannel = (channel: RTCDataChannel) => {
    channel.onopen = () => {
      channel.send(JSON.stringify({ type: 'presence', name: 'Technician', active: true }));
      channel.send(JSON.stringify({ type: 'changeQuality', quality }));
      setPresenterPresent(true);
    };
    channel.onclose = () => {
      setPresenterPresent(false);
      if (dcRef.current === channel) dcRef.current = null;
    };
    channel.onmessage = (event) => {
      try {
        const data = JSON.parse(event.data);
        handleIncomingDataChannelMessage(data);
      } catch (e) {
        console.error('Data channel parse error:', e);
      }
    };
  };

  const handleIncomingDataChannelMessage = (data: any) => {
    switch (data.type) {
      case 'presence':
        setPresenterPresent(data.active);
        break;
      case 'chat':
        setMessages(prev => [...prev, {
          id: Math.random().toString(),
          sender: data.sender || 'Presenter',
          text: data.text,
          timestamp: new Date().toLocaleTimeString([], { hour: '2-digit', minute: '2-digit' })
        }]);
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
      case 'draw-point':
        drawRemotePoint(data);
        break;
      case 'clear-draw':
        clearLocalCanvas();
        break;
      case 'request-clipboard':
        if (window.confirm('Remote presenter requested access to read your clipboard. Allow once?')) {
          navigator.clipboard.readText().then(text => {
            sendDataMessage({ type: 'clipboard', text });
          }).catch(() => {
            sendDataMessage({ type: 'chat', text: '[System] Clipboard access denied by Technician.', sender: 'System' });
          });
        } else {
          sendDataMessage({ type: 'chat', text: '[System] Clipboard access declined by Technician.', sender: 'System' });
        }
        break;
      case 'changeQuality':
        setQuality(data.quality);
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
              sender: 'Presenter',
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

    // Canvas Drawing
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

    const handleCanvasMouseDown = (e: React.MouseEvent<HTMLCanvasElement>) => {
      if (!isDrawingMode) return;
      isMouseDownRef.current = true;
      drawLocalPoint(e, true);
    };

    const handleCanvasMouseMove = (e: React.MouseEvent<HTMLCanvasElement>) => {
      // Send pointer cursor coordinate regardless of drawing mode (for View-only Cursor pointer)
      const canvas = canvasRef.current;
      if (!canvas) return;
      const rect = canvas.getBoundingClientRect();
      const x = (e.clientX - rect.left) / rect.width;
      const y = (e.clientY - rect.top) / rect.height;

      sendDataMessage({ type: 'cursor', x, y });

      if (!isDrawingMode || !isMouseDownRef.current) return;
      drawLocalPoint(e, false);
    };

    const handleCanvasMouseUp = () => {
      isMouseDownRef.current = false;
    };

    const drawLocalPoint = (e: React.MouseEvent<HTMLCanvasElement>, isNew: boolean) => {
      const canvas = canvasRef.current;
      if (!canvas) return;
      const ctx = canvas.getContext('2d');
      if (!ctx) return;

      const rect = canvas.getBoundingClientRect();
      const xRatio = (e.clientX - rect.left) / rect.width;
      const yRatio = (e.clientY - rect.top) / rect.height;

      const x = xRatio * canvas.width;
      const y = yRatio * canvas.height;

      ctx.strokeStyle = drawColor;
      ctx.lineWidth = drawSize;
      ctx.lineCap = 'round';
      ctx.lineJoin = 'round';

      if (isNew) {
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

      const pt = { x: xRatio, y: yRatio, color: drawColor, size: drawSize, isNew };
      drawingHistoryRef.current.push(pt);
      sendDataMessage({ type: 'draw-point', ...pt });
    };

    // Re-establish presenter offer
    async function reestablishPresenterOffer() {
      if (!localStreamRef.current) return;
      try {
        const pc = createPeerConnection(true);
        pcRef.current = pc;
        localStreamRef.current.getTracks().forEach(track => pc.addTrack(track, localStreamRef.current!));

        const offer = await pc.createOffer();
        await pc.setLocalDescription(offer);

        pc.onicecandidate = (event) => {
          if (!event.candidate) {
            setStatus('Awaiting connection from viewer...');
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
        console.error('Failed to re-establish presenter offer:', err);
      }
    }

    // 1. PRESENTER: Share Screen
    const startPresenting = async () => {
      setRole('presenter');
      setStatus('Capturing screen...');
      setErrorMsg('');

      try {
        const stream = await navigator.mediaDevices.getDisplayMedia({
          video: true,
          audio: false
        });

        localStreamRef.current = stream;

        if (videoRef.current) {
          videoRef.current.srcObject = stream;
        }

        stream.getVideoTracks()[0].onended = () => {
          stopSession();
          onClose();
        };

        const pc = createPeerConnection(true);
        pcRef.current = pc;

        stream.getTracks().forEach(track => pc.addTrack(track, stream));

        const offer = await pc.createOffer();
        await pc.setLocalDescription(offer);

        setStatus('Gathering network paths...');

        pc.onicecandidate = (event) => {
          if (!event.candidate) {
            setStatus('Awaiting connection from viewer...');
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
        setErrorMsg(err.message || 'Permission denied or failed to capture screen.');
        setRole('select');
        setStatus('Error');
      }
    };

    const startPollingForAnswer = () => {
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
              setStatus('Connected to viewer');
            }
          }
        } catch (err) {
          console.error('Error polling for answer:', err);
        }
      }, 2000);
    };

    // 2. VIEWER: Watch Screen
    async function startViewing() {
      setRole('viewer');
      setStatus('Looking for presenter offer...');
      setErrorMsg('');

      pollIntervalRef.current = window.setInterval(async () => {
        try {
          const res = await fetch(`/api/RtcSignal/${encodeURIComponent(assetId)}`, {
            credentials: 'include',
            headers: { 'X-Requested-With': 'XMLHttpRequest' }
          });
          const signal = await res.json();

          if (signal && signal.role === 'presenter' && signal.sdp) {
            clearInterval(pollIntervalRef.current!);
            pollIntervalRef.current = null;

            connectToPresenter(signal.sdp);
          }
        } catch (err) {
          console.error('Error polling for offer:', err);
        }
      }, 2000);
    }

    const connectToPresenter = async (offerSdp: any) => {
      setStatus('Connecting...');
      try {
        const pc = createPeerConnection(false);
        pcRef.current = pc;

        pc.ontrack = (event) => {
          if (videoRef.current) {
            const stream = event.streams[0];
            videoRef.current.srcObject = stream;
            setStatus('Live Stream Connected');

            // Setup Statistics / Bandwidth monitor loop
            setupStatsMonitor(pc, stream);
          }
        };

        await pc.setRemoteDescription(new RTCSessionDescription(offerSdp));
        const answer = await pc.createAnswer();
        await pc.setLocalDescription(answer);

        pc.onicecandidate = (event) => {
          if (!event.candidate) {
            setStatus('Handshaking completed...');
            fetch(`/api/RtcSignal/${encodeURIComponent(assetId)}`, {
              method: 'POST',
              credentials: 'include',
              headers: { 'Content-Type': 'application/json', 'X-Requested-With': 'XMLHttpRequest' },
              body: JSON.stringify({ role: 'viewer', sdp: pc.localDescription })
            }).then(() => {
              setStatus('Connected to Presenter');
            }).catch(err => {
              setErrorMsg('Failed to connect signaling handshake.');
            });
          }
        };

      } catch (err: any) {
        setErrorMsg(err.message || 'Failed to connect to screen share session.');
        setRole('select');
        setStatus('Error');
      }
    };

    // Bandwidth Adaptation & WebRTC Stats
    const setupStatsMonitor = (pc: RTCPeerConnection, stream: MediaStream) => {
      let lastBytesReceived = 0;
      let lastTimestamp = Date.now();

      statsIntervalRef.current = window.setInterval(async () => {
        if (!pc || pc.signalingState === 'closed') return;
        try {
          const stats = await pc.getStats();
          stats.forEach(report => {
            if (report.type === 'candidate-pair' && report.state === 'succeeded') {
              setRtt(Math.round(report.currentRoundTripTime * 1000));
            }
            if (report.type === 'inbound-rtp' && report.kind === 'video') {
              setFps(report.framesPerSecond || null);

              // Calculate Bitrate
              const now = Date.now();
              const bytes = report.bytesReceived;
              const deltaBytes = bytes - lastBytesReceived;
              const deltaMs = now - lastTimestamp;

              if (lastBytesReceived > 0 && deltaMs > 0) {
                const kbps = Math.round((deltaBytes * 8) / deltaMs);
                setBitrate(kbps);

                // Bandwidth Adaptation: If packet loss/RTT is extremely high, request lower quality
                if (report.packetsLost > 50 && quality === 'high') {
                  selectQuality('medium');
                }
              }
              lastBytesReceived = bytes;
              lastTimestamp = now;
            }
          });
        } catch (err) {
          console.error('Error fetching WebRTC stats:', err);
        }
      }, 2000);
    };

    // Recording API
    const startRecording = () => {
      if (!videoRef.current || !videoRef.current.srcObject) {
        setErrorMsg('No active video stream to record.');
        return;
      }
      const stream = videoRef.current.srcObject as MediaStream;
      recordedChunksRef.current = [];

      try {
        const mediaRecorder = new MediaRecorder(stream, { mimeType: 'video/webm;codecs=vp8' });
        mediaRecorder.ondataavailable = (e) => {
          if (e.data && e.data.size > 0) {
            recordedChunksRef.current.push(e.data);
          }
        };
        mediaRecorder.onstop = () => {
          const blob = new Blob(recordedChunksRef.current, { type: 'video/webm' });
          const url = URL.createObjectURL(blob);
          const a = document.createElement('a');
          a.href = url;
          a.download = `Session_Recording_${assetId}_${Date.now()}.webm`;
          a.click();
          URL.revokeObjectURL(url);
        };

        mediaRecorderRef.current = mediaRecorder;
        mediaRecorder.start(1000); // chunk every second
        setIsRecording(true);
      } catch (err: any) {
        setErrorMsg('Recording not supported or failed to start: ' + err.message);
      }
    };

    const stopRecording = () => {
      if (mediaRecorderRef.current && isRecording) {
        mediaRecorderRef.current.stop();
        setIsRecording(false);
      }
    };

    // Send Text Message
    const handleSendMessage = (e: React.FormEvent) => {
      e.preventDefault();
      if (!chatInput.trim()) return;

      const newMessage: ChatMessage = {
        id: Math.random().toString(),
        sender: 'Technician',
        text: chatInput,
        timestamp: new Date().toLocaleTimeString([], { hour: '2-digit', minute: '2-digit' })
      };

      setMessages(prev => [...prev, newMessage]);
      sendDataMessage({ type: 'chat', text: chatInput, sender: 'Technician' });
      setChatInput('');
    };

    // Send File over Data Channel
    const handleSendFile = (e: React.ChangeEvent<HTMLInputElement>) => {
      const file = e.target.files?.[0];
      if (!file) return;

      const reader = new FileReader();
      reader.onload = () => {
        const arrayBuffer = reader.result as ArrayBuffer;
        const fileId = Math.random().toString(36).substring(7);

        // Convert buffer to Base64
        let binary = '';
        const bytes = new Uint8Array(arrayBuffer);
        for (let i = 0; i < bytes.byteLength; i++) {
          binary += String.fromCharCode(bytes[i]);
        }
        const base64String = btoa(binary);

        // Metadata
        sendDataMessage({
          type: 'file-meta',
          id: fileId,
          name: file.name,
          size: file.size,
          mimeType: file.type
        });

        // Split into chunks of 16KB (16384 bytes)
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

            // Yield to CPU to prevent locking the main thread
            setTimeout(sendNextChunk, 10);
          } else {
            // Success message local
            setMessages(prev => [...prev, {
              id: Math.random().toString(),
              sender: 'Technician',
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

    // Clipboard Utilities
    const requestPresenterClipboard = () => {
      sendDataMessage({ type: 'request-clipboard' });
    };

    const pushClipboardToPresenter = () => {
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

    const requestMonitorSwitch = () => {
      sendDataMessage({ type: 'request-monitor-switch' });
      setMessages(prev => [...prev, {
        id: Math.random().toString(),
        sender: 'System',
        text: 'Requested presenter to change/switch monitor.',
        timestamp: new Date().toLocaleTimeString([], { hour: '2-digit', minute: '2-digit' })
      }]);
    };

    return (
      <div className="fixed inset-0 z-50 flex items-center justify-center p-4 bg-slate-950/80 backdrop-blur-sm">
        <div className="relative w-full max-w-6xl bg-slate-900 rounded-2xl border border-slate-800 shadow-2xl overflow-hidden flex flex-col h-[90vh]">

          {/* Modal Header */}
          <div className="flex items-center justify-between px-6 py-4 border-b border-slate-800 bg-slate-950">
            <div className="flex items-center gap-3">
              <div className="w-8 h-8 rounded-lg bg-sky-500 flex items-center justify-center text-white">
                <Monitor size={16} />
              </div>
              <div>
                <h2 className="font-sans text-sm font-bold text-white flex items-center gap-2">
                  Screen Sharing Session
                  {presenterPresent ? (
                    <span className="flex items-center gap-1 text-[10px] bg-emerald-500/10 text-emerald-400 border border-emerald-500/20 px-2 py-0.5 rounded-full">
                      <UserCheck size={10} /> User Connected
                    </span>
                  ) : (
                    <span className="text-[10px] bg-amber-500/10 text-amber-400 border border-amber-500/20 px-2 py-0.5 rounded-full">
                      Awaiting Connection
                    </span>
                  )}
                </h2>
                <p className="font-mono text-[11px] text-slate-400 ">Session ID: {assetId}</p>
              </div>
            </div>
            <div className="flex items-center gap-3">
              {role !== 'select' && (
                <div className="flex items-center gap-2 text-xs font-mono text-slate-400 bg-slate-800 px-3 py-1 rounded-md border border-slate-700">
                  <Wifi size={14} className={rtt && rtt < 100 ? 'text-emerald-400' : 'text-amber-400'} />
                  <span>{rtt !== null ? `${rtt}ms RTT` : 'No Stats'}</span>
                  {fps && <span className="border-l border-slate-700 pl-2">{fps} FPS</span>}
                  {bitrate && <span className="border-l border-slate-700 pl-2">{bitrate} kbps</span>}
                </div>
              )}
              <button
                type="button"
                onClick={() => { stopSession(); onClose(); }}
                className="p-1.5 rounded-lg text-slate-400 hover:text-slate-200 hover:bg-slate-800 transition-colors"
              >
                <X size={18} />
              </button>
            </div>
          </div>

          {/* Modal Body */}
          <div className="flex-1 overflow-hidden flex bg-slate-900 text-white relative">

            {role === 'select' && (
              <div className="flex-1 flex items-center justify-center">
                <div className="max-w-md w-full text-center space-y-6 p-8 bg-slate-800 rounded-2xl border border-slate-700 shadow-xl animate-in zoom-in-95 duration-200">
                  <div className="space-y-2">
                    <h3 className="font-sans text-base font-bold">Select Sharing Mode</h3>
                    <p className="font-sans text-xs text-slate-400">Choose whether you want to present your screen or view the user's shared screen.</p>
                  </div>

                  <div className="grid grid-cols-2 gap-4">
                    <button
                      type="button"
                      onClick={startPresenting}
                      className="flex flex-col items-center justify-center gap-3 p-6 rounded-xl border border-slate-700 hover:border-sky-500 bg-slate-850 hover:bg-sky-500/10 transition-colors group cursor-pointer"
                    >
                      <Monitor size={36} className="text-slate-400 group-hover:text-sky-400 transition-colors" />
                      <span className="font-sans text-xs font-bold">Share Screen</span>
                    </button>
                    <button
                      type="button"
                      onClick={startViewing}
                      className="flex flex-col items-center justify-center gap-3 p-6 rounded-xl border border-slate-700 hover:border-sky-500 bg-slate-850 hover:bg-sky-500/10 transition-colors group cursor-pointer"
                    >
                      <Video size={36} className="text-slate-400 group-hover:text-sky-400 transition-colors" />
                      <span className="font-sans text-xs font-bold">Watch Screen</span>
                    </button>
                  </div>

                  <div className="border-t border-slate-700/65 pt-6 text-center space-y-3">
                    <p className="font-sans text-[11px] text-slate-400">Need full remote mouse and keyboard control?</p>
                    <button
                      type="button"
                      onClick={() => { window.location.href = 'ms-quickassist:'; }}
                      className="inline-flex items-center justify-center gap-2 w-full py-2 bg-slate-700 hover:bg-slate-600 text-white text-xs font-semibold rounded-lg transition-colors cursor-pointer border border-slate-600"
                    >
                      <ExternalLink size={14} />
                      Launch Microsoft Quick Assist
                    </button>
                  </div>
                </div>
              </div>
            )}

            {role !== 'select' && (
              <div className="flex-1 flex overflow-hidden">

                {/* Left Column: Video screen & Annotation canvas */}
                <div className="flex-1 flex flex-col justify-between p-4 overflow-hidden relative">

                  {/* Viewport container */}
                  <div className="flex-1 w-full bg-slate-950 rounded-xl border border-slate-800 overflow-hidden flex items-center justify-center relative group">
                    <video
                      ref={videoRef}
                      autoPlay
                      playsInline
                      className="w-full h-full object-contain"
                    />

                    {/* Draw Annotation Canvas */}
                    <canvas
                      ref={canvasRef}
                      onMouseDown={handleCanvasMouseDown}
                      onMouseMove={handleCanvasMouseMove}
                      onMouseUp={handleCanvasMouseUp}
                      onMouseLeave={handleCanvasMouseUp}
                      width={1280}
                      height={720}
                      className={`absolute inset-0 w-full h-full object-contain z-10 ${isDrawingMode ? 'cursor-crosshair' : 'cursor-default'}`}
                    />

                    {status.toLowerCase().includes('connected') && (
                      <button
                        type="button"
                        onClick={handleFullScreen}
                        className="absolute bottom-4 right-4 p-2 bg-slate-900/80 hover:bg-slate-800 text-white rounded-lg transition-colors border border-slate-700/80 cursor-pointer flex items-center justify-center gap-1.5 text-xs z-20 shadow-lg"
                      >
                        <Maximize size={14} />
                        <span>Full Screen</span>
                      </button>
                    )}

                    {status.includes('Awaiting') && (
                      <div className="absolute inset-0 flex flex-col items-center justify-center bg-slate-950/90 gap-3 text-center p-4 z-20">
                        <Loader2 size={36} className="text-sky-500 animate-spin" />
                        <p className="font-sans text-sm font-bold text-white">Session Ready</p>
                        <p className="font-sans text-xs text-slate-400 max-w-xs">Ask the IT Support representative to join session code <span className="font-mono bg-slate-800 px-2 py-0.5 rounded text-white font-bold">{assetId}</span></p>
                      </div>
                    )}

                    {status.includes('Looking') && (
                      <div className="absolute inset-0 flex flex-col items-center justify-center bg-slate-950/90 gap-3 text-center p-4 z-20">
                        <Loader2 size={36} className="text-sky-500 animate-spin" />
                        <p className="font-sans text-sm font-bold text-white">Connecting...</p>
                        <p className="font-sans text-xs text-slate-400 max-w-xs">Waiting for the user to start screen sharing...</p>
                        <div className="mt-2 p-3 bg-slate-800 rounded-lg border border-slate-700 w-full max-w-sm">
                          <p className="text-[10px] text-slate-400 font-mono mb-1.5  text-center">Share this support link:</p>
                          <input
                            type="text"
                            readOnly
                            onClick={(e) => (e.target as HTMLInputElement).select()}
                            className="w-full bg-slate-900 border border-slate-700 rounded px-2.5 py-1 text-[11px] font-mono text-sky-400 select-all outline-none text-center cursor-pointer"
                            value={`${window.location.origin}/#support-share?id=${encodeURIComponent(assetId)}`}
                          />
                        </div>
                      </div>
                    )}
                  </div>

                  {/* Toolbar */}
                  <div className="mt-3 flex items-center justify-between gap-3 text-xs bg-slate-950/50 p-2.5 rounded-lg border border-slate-800 shrink-0">
                    <div className="flex items-center gap-3">
                      {/* Recording button */}
                      {role === 'viewer' && (
                        <button
                          type="button"
                          onClick={isRecording ? stopRecording : startRecording}
                          className={`px-3 py-1.5 rounded-md flex items-center gap-1.5 font-bold transition-colors cursor-pointer ${isRecording
                              ? 'bg-rose-600 text-white animate-pulse'
                              : 'bg-slate-800 hover:bg-slate-700 text-slate-200 border border-slate-700'
                            }`}
                        >
                          <span className={`w-2 h-2 rounded-full ${isRecording ? 'bg-white' : 'bg-rose-500'}`} />
                          <span>{isRecording ? `Recording (${recordingDuration}s)` : 'Record Session'}</span>
                        </button>
                      )}

                      {/* Annotations bar */}
                      <div className="flex items-center gap-2 border-l border-slate-800 pl-3">
                        <button
                          type="button"
                          onClick={() => setIsDrawingMode(!isDrawingMode)}
                          className={`p-1.5 rounded transition-colors cursor-pointer ${isDrawingMode
                              ? 'bg-sky-500 text-white'
                              : 'bg-slate-800 hover:bg-slate-700 text-slate-300'
                            }`}
                          title="Toggle Annotations"
                        >
                          <Paintbrush size={15} />
                        </button>

                        {isDrawingMode && (
                          <>
                            <div className="flex gap-1">
                              {['#ff3b30', '#34c759', '#007aff', '#ffcc00'].map(c => (
                                <button
                                  key={c}
                                  type="button"
                                  onClick={() => setDrawColor(c)}
                                  style={{ backgroundColor: c }}
                                  className={`w-5 h-5 rounded-full border cursor-pointer transition-transform ${drawColor === c ? 'scale-125 border-white' : 'border-transparent'
                                    }`}
                                />
                              ))}
                            </div>
                            <input
                              type="range"
                              min="1"
                              max="10"
                              value={drawSize}
                              onChange={(e) => setDrawSize(parseInt(e.target.value))}
                              className="w-16 accent-sky-500"
                            />
                            <button
                              type="button"
                              onClick={clearLocalCanvas}
                              className="p-1 text-slate-400 hover:text-slate-200 cursor-pointer"
                              title="Clear local annotations"
                            >
                              <Trash2 size={14} />
                            </button>
                            <button
                              type="button"
                              onClick={() => sendDataMessage({ type: 'clear-draw' })}
                              className="px-2 py-1 bg-slate-800 hover:bg-slate-700 text-slate-300 rounded border border-slate-700 text-[10px] cursor-pointer"
                            >
                              Clear Remote
                            </button>
                          </>
                        )}
                      </div>
                    </div>

                    {/* Actions & control */}
                    <div className="flex items-center gap-2">
                      <button
                        type="button"
                        onClick={requestMonitorSwitch}
                        className="px-2.5 py-1.5 bg-slate-800 hover:bg-slate-700 text-slate-200 rounded border border-slate-700 flex items-center gap-1 cursor-pointer"
                      >
                        <RefreshCw size={13} />
                        <span>Request Switch Screen</span>
                      </button>

                      <button
                        type="button"
                        onClick={() => { stopSession(); setRole('select'); }}
                        className="px-3 py-1.5 bg-rose-600 hover:bg-rose-500 text-white font-bold rounded cursor-pointer transition-colors"
                      >
                        Disconnect
                      </button>
                    </div>
                  </div>

                </div>

                {/* Right Column: Chat panel & Tools */}
                {showChat && (
                  <div className="w-80 border-l border-slate-800 flex flex-col bg-slate-950 shrink-0">
                    <div className="p-4 border-b border-slate-800 bg-slate-950 flex items-center justify-between">
                      <div className="flex items-center gap-2">
                        <MessageSquare size={16} className="text-sky-400" />
                        <span className="font-bold text-xs">Diagnostic Session Chat</span>
                      </div>

                      {/* Clipboard toolbar */}
                      <div className="flex gap-1">
                        <button
                          type="button"
                          onClick={pushClipboardToPresenter}
                          className="p-1 hover:bg-slate-800 text-slate-400 hover:text-slate-200 rounded cursor-pointer"
                          title="Push Clipboard to User"
                        >
                          <Upload size={13} />
                        </button>
                        <button
                          type="button"
                          onClick={requestPresenterClipboard}
                          className="p-1 hover:bg-slate-800 text-slate-400 hover:text-slate-200 rounded cursor-pointer"
                          title="Request User Clipboard"
                        >
                          <Download size={13} />
                        </button>
                      </div>
                    </div>

                    {/* Messages list */}
                    <div className="flex-1 overflow-y-auto p-4 space-y-3 scrollbar-thin">
                      {messages.length === 0 ? (
                        <div className="text-center py-8 text-slate-500 text-xs font-sans">
                          <p>No messages yet.</p>
                          <p className="mt-1">Messages sent here are fully encrypted peer-to-peer.</p>
                        </div>
                      ) : (
                        messages.map((m) => (
                          <div
                            key={m.id}
                            className={`flex flex-col ${m.sender === 'System' ? 'items-center text-center' : m.sender === 'Technician' ? 'items-end' : 'items-start'}`}
                          >
                            {m.sender !== 'System' && (
                              <span className="text-[10px] text-slate-400 mb-0.5 font-sans">
                                {m.sender} • {m.timestamp}
                              </span>
                            )}
                            <div className={`p-2.5 rounded-lg text-xs max-w-[90%] font-sans ${m.sender === 'System'
                                ? 'bg-slate-800/40 text-slate-400 border border-slate-800/80 font-mono text-[10px] py-1 px-2.5 rounded-md'
                                : m.sender === 'Technician'
                                  ? 'bg-sky-500 text-white rounded-tr-none'
                                  : 'bg-slate-800 text-slate-100 rounded-tl-none border border-slate-700'
                              }`}>
                              <p>{m.text}</p>

                              {/* Download file button if present */}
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
                        <div className="bg-slate-900 border border-slate-800 rounded-lg p-3 space-y-2">
                          <div className="flex items-center justify-between text-[10px] font-mono text-slate-400">
                            <span className="truncate max-w-[150px]">{fileTransfer.direction === 'in' ? 'Receiving:' : 'Sending:'} {fileTransfer.name}</span>
                            <span>{fileTransfer.progress}%</span>
                          </div>
                          <div className="w-full h-1 bg-slate-800 rounded-full overflow-hidden">
                            <div className="h-full bg-sky-500 transition-[width] duration-100" style={{ width: `${fileTransfer.progress}%` }} />
                          </div>
                        </div>
                      )}
                    </div>

                    {/* Input form */}
                    <form onSubmit={handleSendMessage} className="p-3 border-t border-slate-800 bg-slate-950 flex gap-2">
                      <label className="p-2 bg-slate-800 hover:bg-slate-700 text-slate-400 hover:text-slate-200 rounded cursor-pointer flex items-center justify-center shrink-0 border border-slate-700">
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
                        className="flex-1 bg-slate-900 border border-slate-850 rounded px-3 py-1.5 text-xs text-white focus:outline-none focus:border-sky-500"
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
              </div>
            )}

            {errorMsg && (
              <div className="absolute top-4 left-4 right-4 bg-rose-950 border border-rose-800 p-3 rounded-lg flex items-center gap-3 text-xs text-rose-200 z-50">
                <AlertCircle size={16} className="text-rose-500 shrink-0" />
                <p className="flex-1">{errorMsg}</p>
                <button onClick={() => setErrorMsg('')} className="text-xs hover:text-white font-bold px-2">Dismiss</button>
              </div>
            )}
          </div>

        </div>
      </div>
    );
  }
}



function reestablishPresenterOffer() {
  throw new Error('Function not implemented.');
}

function startViewing() {
  throw new Error('Function not implemented.');
}

