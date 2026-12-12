/**
 * @license
 * SPDX-License-Identifier: Apache-2.0
 */

import React, { useState, useEffect, useRef, useCallback } from 'react';
import {
  Film,
  X,
  Search,
  Download,
  Play,
  Pause,
  RefreshCw,
  Clock,
  User,
  Monitor,
  HardDrive,
  Maximize2,
  AlertCircle,
  Volume2,
  VolumeX,
  RotateCcw
} from 'lucide-react';
import { api } from '../lib/api';

export interface RecordingItem {
  name: string;
  fileName: string;
  dateFolder: string;
  size: number;
  createdOn: string;
  device: string;
  technician: string;
  streamUrl: string;
  downloadUrl: string;
  isLegacy?: boolean;
  playable?: boolean;
}

interface RecordingsModalProps {
  isOpen: boolean;
  onClose: () => void;
  selectedDevice?: { id: string; name?: string; serial?: string } | null;
}

export default function RecordingsModal({
  isOpen,
  onClose,
  selectedDevice
}: RecordingsModalProps) {
  const [recordings, setRecordings] = useState<RecordingItem[]>([]);
  const [loading, setLoading] = useState<boolean>(true);
  const [error, setError] = useState<string | null>(null);
  const [searchQuery, setSearchQuery] = useState<string>('');
  
  // Active playing video state
  const [activeRecording, setActiveRecording] = useState<RecordingItem | null>(null);
  const [isPlaying, setIsPlaying] = useState<boolean>(false);
  const [playbackRate, setPlaybackRate] = useState<number>(1);
  const [isMuted, setIsMuted] = useState<boolean>(false);
  const [currentTime, setCurrentTime] = useState<number>(0);
  const [duration, setDuration] = useState<number>(0);
  const [filterByDevice, setFilterByDevice] = useState<boolean>(!!selectedDevice);

  const videoRef = useRef<HTMLVideoElement | null>(null);

  const loadRecordings = useCallback(async () => {
    try {
      setLoading(true);
      setError(null);
      const deviceParam = filterByDevice && selectedDevice ? selectedDevice.id : undefined;
      const data = await api.getRecordings(deviceParam);
      setRecordings(data || []);
    } catch (err: unknown) {
      console.error('Failed to load recordings:', err);
      const errorMessage = err instanceof Error ? err.message : 'Failed to load recordings from server.';
      setError(errorMessage);
    } finally {
      setLoading(false);
    }
  }, [filterByDevice, selectedDevice]);

  useEffect(() => {
    if (isOpen) {
      setFilterByDevice(!!selectedDevice);
      loadRecordings();
    } else {
      setActiveRecording(null);
      setIsPlaying(false);
    }
  }, [isOpen, selectedDevice, filterByDevice, loadRecordings]);

  if (!isOpen) return null;

  const formatFileSize = (bytes: number) => {
    if (!bytes || bytes === 0) return '0 B';
    const k = 1024;
    const sizes = ['B', 'KB', 'MB', 'GB'];
    const i = Math.floor(Math.log(bytes) / Math.log(k));
    return parseFloat((bytes / Math.pow(k, i)).toFixed(2)) + ' ' + sizes[i];
  };

  const formatDateTime = (isoString: string) => {
    try {
      const date = new Date(isoString);
      return date.toLocaleString(undefined, {
        year: 'numeric',
        month: 'short',
        day: 'numeric',
        hour: '2-digit',
        minute: '2-digit',
        second: '2-digit'
      });
    } catch {
      return isoString;
    }
  };

  const formatTime = (secs: number) => {
    if (isNaN(secs)) return '0:00';
    const mins = Math.floor(secs / 60);
    const remainingSecs = Math.floor(secs % 60);
    return `${mins}:${remainingSecs < 10 ? '0' : ''}${remainingSecs}`;
  };

  const filteredRecordings = recordings.filter((r) => {
    const q = searchQuery.toLowerCase();
    return (
      r.name.toLowerCase().includes(q) ||
      r.device.toLowerCase().includes(q) ||
      r.technician.toLowerCase().includes(q) ||
      r.dateFolder.toLowerCase().includes(q)
    );
  });

  const handlePlayVideo = (rec: RecordingItem) => {
    if (rec.isLegacy || rec.playable === false) return;
    setActiveRecording(rec);
    setIsPlaying(true);
  };

  const togglePlay = () => {
    if (!videoRef.current) return;
    if (videoRef.current.paused) {
      videoRef.current.play();
      setIsPlaying(true);
    } else {
      videoRef.current.pause();
      setIsPlaying(false);
    }
  };

  const handleSpeedChange = (rate: number) => {
    setPlaybackRate(rate);
    if (videoRef.current) {
      videoRef.current.playbackRate = rate;
    }
  };

  const handleSeek = (e: React.ChangeEvent<HTMLInputElement>) => {
    const newTime = parseFloat(e.target.value);
    setCurrentTime(newTime);
    if (videoRef.current) {
      videoRef.current.currentTime = newTime;
    }
  };

  const toggleFullscreen = () => {
    if (videoRef.current) {
      if (document.fullscreenElement) {
        document.exitFullscreen();
      } else {
        videoRef.current.requestFullscreen();
      }
    }
  };

  return (
    <div className="fixed inset-0 z-50 flex items-center justify-center p-4 bg-black/60 backdrop-blur-xs animate-in fade-in duration-200">
      <div className="bg-[var(--bg-card)] border border-[var(--border)] rounded-xl shadow-2xl w-full max-w-5xl max-h-[90vh] flex flex-col overflow-hidden text-[var(--text-primary)]">
        
        {/* Header */}
        <div className="px-6 py-4 border-b border-[var(--border)] flex items-center justify-between bg-[var(--bg-surface)] shrink-0">
          <div className="flex items-center gap-3">
            <div className="p-2 rounded-lg bg-violet-500/10 text-violet-500 border border-violet-500/20">
              <Film size={20} />
            </div>
            <div>
              <div className="flex items-center gap-2">
                <h2 className="text-base font-semibold">Remote Control Recordings</h2>
                <span className="px-2 py-0.5 text-xs font-medium rounded-full bg-[var(--bg-surface-2)] text-[var(--text-muted)] border border-[var(--border)]">
                  {filteredRecordings.length}
                </span>
              </div>
              <p className="text-xs text-[var(--text-muted)] mt-0.5">
                Encrypted remote sessions with in-browser streaming and direct download
              </p>
            </div>
          </div>

          <div className="flex items-center gap-2">
            <button
              onClick={loadRecordings}
              title="Refresh"
              className="p-2 rounded-lg hover:bg-[var(--bg-hover)] text-[var(--text-muted)] hover:text-[var(--text-primary)] transition-colors cursor-pointer"
            >
              <RefreshCw size={16} className={loading ? 'animate-spin' : ''} />
            </button>
            <button
              onClick={onClose}
              className="p-2 rounded-lg hover:bg-[var(--bg-hover)] text-[var(--text-muted)] hover:text-[var(--text-primary)] transition-colors cursor-pointer"
            >
              <X size={18} />
            </button>
          </div>
        </div>

        {/* Device Filter Banner if Scoped */}
        {selectedDevice && (
          <div className="px-6 py-2 bg-violet-950/20 border-b border-violet-800/30 flex items-center justify-between text-xs">
            <div className="flex items-center gap-2 text-violet-300">
              <Monitor size={14} />
              <span>
                Filtered by Device: <strong>{selectedDevice.name || selectedDevice.serial || selectedDevice.id}</strong>
              </span>
            </div>
            <button
              onClick={() => setFilterByDevice(!filterByDevice)}
              className="text-xs text-sky-400 hover:underline cursor-pointer"
            >
              {filterByDevice ? 'Show all organization recordings' : 'Filter by this device only'}
            </button>
          </div>
        )}

        {/* Video Player Theater Mode (Instant In-Browser Streaming) */}
        {activeRecording && (
          <div className="bg-black border-b border-[var(--border)] p-4 flex flex-col items-center shrink-0">
            <div className="w-full max-w-4xl flex items-center justify-between pb-2 text-xs text-zinc-300">
              <div className="flex items-center gap-2 truncate">
                <span className="w-2 h-2 rounded-full bg-emerald-500 animate-pulse"></span>
                <span className="font-semibold text-white truncate">{activeRecording.device}</span>
                <span className="text-zinc-500">|</span>
                <span className="text-zinc-400">Technician: {activeRecording.technician}</span>
                <span className="text-zinc-500">|</span>
                <span className="text-zinc-400">{formatDateTime(activeRecording.createdOn)}</span>
              </div>
              <div className="flex items-center gap-2 shrink-0">
                <a
                  href={activeRecording.downloadUrl}
                  download
                  className="px-2.5 py-1 rounded bg-zinc-800 hover:bg-zinc-700 text-white flex items-center gap-1.5 transition-colors cursor-pointer text-xs"
                >
                  <Download size={13} />
                  <span>Download</span>
                </a>
                <button
                  onClick={() => setActiveRecording(null)}
                  className="p-1 rounded hover:bg-zinc-800 text-zinc-400 hover:text-white transition-colors cursor-pointer"
                  title="Close Player"
                >
                  <X size={16} />
                </button>
              </div>
            </div>

            {/* Video Canvas / Element */}
            <div className="relative w-full max-w-4xl bg-zinc-950 rounded-lg overflow-hidden border border-zinc-800 shadow-xl">
              <video
                ref={videoRef}
                src={activeRecording.streamUrl}
                autoPlay
                className="w-full h-auto max-h-[50vh] object-contain bg-black"
                onPlay={() => setIsPlaying(true)}
                onPause={() => setIsPlaying(false)}
                onTimeUpdate={() => {
                  if (videoRef.current) {
                    setCurrentTime(videoRef.current.currentTime);
                    setDuration(videoRef.current.duration || 0);
                  }
                }}
                onLoadedMetadata={() => {
                  if (videoRef.current) {
                    setDuration(videoRef.current.duration || 0);
                  }
                }}
              />

              {/* In-Player Custom Controls Bar */}
              <div className="bg-zinc-900/90 border-t border-zinc-800 px-4 py-2.5 flex items-center justify-between text-xs text-white">
                <div className="flex items-center gap-3">
                  <button
                    onClick={togglePlay}
                    className="p-1.5 rounded-full bg-violet-600 hover:bg-violet-500 text-white transition-colors cursor-pointer"
                  >
                    {isPlaying ? <Pause size={14} /> : <Play size={14} className="ml-0.5" />}
                  </button>

                  <button
                    onClick={() => {
                      if (videoRef.current) {
                        videoRef.current.currentTime = 0;
                      }
                    }}
                    title="Restart"
                    className="p-1 text-zinc-400 hover:text-white cursor-pointer"
                  >
                    <RotateCcw size={14} />
                  </button>

                  <div className="text-[11px] font-mono text-zinc-300">
                    {formatTime(currentTime)} / {formatTime(duration)}
                  </div>
                </div>

                {/* Scrubber */}
                <div className="flex-1 mx-4 flex items-center">
                  <input
                    type="range"
                    min={0}
                    max={duration || 100}
                    step={0.1}
                    value={currentTime}
                    onChange={handleSeek}
                    className="w-full h-1.5 bg-zinc-700 rounded-lg appearance-none cursor-pointer accent-violet-500"
                  />
                </div>

                {/* Right controls: Speed, Mute, Fullscreen */}
                <div className="flex items-center gap-2.5">
                  <div className="flex items-center bg-zinc-800 rounded p-0.5 text-[11px]">
                    {[0.5, 1, 1.5, 2].map((rate) => (
                      <button
                        key={rate}
                        onClick={() => handleSpeedChange(rate)}
                        className={`px-1.5 py-0.5 rounded ${playbackRate === rate ? 'bg-violet-600 text-white font-bold' : 'text-zinc-400 hover:text-white'} cursor-pointer`}
                      >
                        {rate}x
                      </button>
                    ))}
                  </div>

                  <button
                    onClick={() => {
                      if (videoRef.current) {
                        videoRef.current.muted = !videoRef.current.muted;
                        setIsMuted(videoRef.current.muted);
                      }
                    }}
                    className="p-1 text-zinc-400 hover:text-white cursor-pointer"
                  >
                    {isMuted ? <VolumeX size={15} /> : <Volume2 size={15} />}
                  </button>

                  <button
                    onClick={toggleFullscreen}
                    title="Fullscreen"
                    className="p-1 text-zinc-400 hover:text-white cursor-pointer"
                  >
                    <Maximize2 size={15} />
                  </button>
                </div>
              </div>
            </div>
          </div>
        )}

        {/* Filter / Search Bar */}
        <div className="p-4 border-b border-[var(--border)] bg-[var(--bg-surface)] flex items-center gap-3 shrink-0">
          <div className="relative flex-1">
            <Search size={15} className="absolute left-3 top-1/2 -translate-y-1/2 text-[var(--text-muted)]" />
            <input
              type="text"
              placeholder="Search by device name, serial, or technician..."
              value={searchQuery}
              onChange={(e) => setSearchQuery(e.target.value)}
              className="w-full pl-9 pr-4 py-1.5 text-xs bg-[var(--bg-card)] border border-[var(--border)] rounded-md focus:outline-none focus:ring-1 focus:ring-violet-500 text-[var(--text-primary)]"
            />
          </div>
        </div>

        {/* Content Body */}
        <div className="flex-1 overflow-y-auto p-4 space-y-2">
          {error && (
            <div className="p-3 bg-red-500/10 border border-red-500/20 rounded-lg flex items-center gap-2 text-xs text-red-400">
              <AlertCircle size={15} className="shrink-0" />
              <span>{error}</span>
            </div>
          )}

          {loading ? (
            <div className="py-12 flex flex-col items-center justify-center gap-2 text-[var(--text-muted)]">
              <RefreshCw size={24} className="animate-spin text-violet-500" />
              <span className="text-xs">Loading encrypted recordings...</span>
            </div>
          ) : filteredRecordings.length === 0 ? (
            <div className="py-16 text-center space-y-3">
              <div className="w-12 h-12 rounded-full bg-[var(--bg-surface)] border border-[var(--border)] flex items-center justify-center mx-auto text-[var(--text-muted)]">
                <Film size={24} />
              </div>
              <h3 className="text-sm font-semibold text-[var(--text-primary)]">No session recordings found</h3>
              <p className="text-xs text-[var(--text-muted)] max-w-md mx-auto">
                {searchQuery
                  ? 'No recordings match your current search query.'
                  : 'Session recordings will automatically appear here once remote control sessions take place with recording enabled.'}
              </p>
            </div>
          ) : (
            <div className="border border-[var(--border)] rounded-lg overflow-hidden divide-y divide-[var(--border)]">
              {filteredRecordings.map((rec, index) => {
                const isCurrentlyPlaying = activeRecording?.fileName === rec.fileName;
                return (
                  <div
                    key={`${rec.fileName}-${index}`}
                    className={`p-3.5 flex items-center justify-between gap-4 transition-colors ${
                      isCurrentlyPlaying
                        ? 'bg-violet-500/10 border-l-4 border-l-violet-500'
                        : 'bg-[var(--bg-card)] hover:bg-[var(--bg-hover)]'
                    }`}
                  >
                    <div className="flex items-center gap-3.5 min-w-0">
                      <div className={`p-2.5 rounded-lg shrink-0 ${isCurrentlyPlaying ? 'bg-violet-600 text-white' : 'bg-[var(--bg-surface)] text-violet-400 border border-[var(--border)]'}`}>
                        <Film size={18} />
                      </div>

                      <div className="min-w-0">
                        <div className="flex items-center gap-2">
                          <span className="text-xs font-semibold text-[var(--text-primary)] truncate">
                            {rec.device}
                          </span>
                          <span className="px-2 py-0.5 text-[10px] font-mono rounded bg-[var(--bg-surface-2)] text-[var(--text-muted)] border border-[var(--border)] shrink-0">
                            {formatFileSize(rec.size)}
                          </span>
                        </div>

                        <div className="flex items-center gap-3 mt-1 text-[11px] text-[var(--text-muted)]">
                          <span className="flex items-center gap-1">
                            <Clock size={12} />
                            <span>{formatDateTime(rec.createdOn)}</span>
                          </span>
                          <span>•</span>
                          <span className="flex items-center gap-1">
                            <User size={12} />
                            <span>Technician: <strong className="text-[var(--text-primary)]">{rec.technician}</strong></span>
                          </span>
                        </div>
                      </div>
                    </div>

                    <div className="flex items-center gap-2 shrink-0">
                      {rec.isLegacy || rec.playable === false ? (
                        <span
                          title="Legacy recording format — playback is no longer supported"
                          className="px-3 py-1.5 rounded-md text-xs font-medium text-zinc-500 border border-[var(--border)] bg-[var(--bg-surface)] cursor-not-allowed"
                        >
                          Legacy
                        </span>
                      ) : (
                        <>
                          <button
                            onClick={() => handlePlayVideo(rec)}
                            className={`px-3 py-1.5 rounded-md text-xs font-medium flex items-center gap-1.5 transition-colors cursor-pointer shadow-xs ${
                              isCurrentlyPlaying
                                ? 'bg-violet-600 hover:bg-violet-500 text-white'
                                : 'bg-violet-500/15 hover:bg-violet-500/25 text-violet-400 border border-violet-500/30'
                            }`}
                          >
                            <Play size={13} className="fill-current" />
                            <span>{isCurrentlyPlaying ? 'Playing' : 'Play'}</span>
                          </button>

                          <a
                            href={rec.downloadUrl}
                            download
                            title="Download Decrypted WebM"
                            className="p-1.5 rounded-md border border-[var(--border)] bg-[var(--bg-surface)] hover:bg-[var(--bg-hover)] text-[var(--text-muted)] hover:text-[var(--text-primary)] transition-colors cursor-pointer"
                          >
                            <Download size={14} />
                          </a>
                        </>
                      )}
                    </div>
                  </div>
                );
              })}
            </div>
          )}
        </div>

        {/* Footer */}
        <div className="px-6 py-3 border-t border-[var(--border)] bg-[var(--bg-surface)] flex items-center justify-between text-xs text-[var(--text-muted)] shrink-0">
          <span className="flex items-center gap-1.5">
            <HardDrive size={13} />
            <span>Encrypted at rest with AES-256 (60-day auto-retention)</span>
          </span>
          <button
            onClick={onClose}
            className="px-4 py-1.5 text-xs font-medium rounded-md border border-[var(--border)] bg-[var(--bg-card)] hover:bg-[var(--bg-hover)] text-[var(--text-primary)] transition-colors cursor-pointer"
          >
            Close
          </button>
        </div>

      </div>
    </div>
  );
}
