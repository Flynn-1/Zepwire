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
  variant?: 'modal' | 'tab';
}

export default function RecordingsModal({
  isOpen,
  onClose,
  selectedDevice,
  variant = 'modal'
}: RecordingsModalProps) {
  const [recordings, setRecordings] = useState<RecordingItem[]>([]);
  const [loading, setLoading] = useState<boolean>(true);
  const [error, setError] = useState<string | null>(null);
  const [searchQuery, setSearchQuery] = useState<string>('');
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

  const isTab = variant === 'tab';

  const content = (
      <div className={isTab
        ? 'w-full space-y-4 text-[var(--text-primary)]'
        : 'bg-[var(--bg-surface)] border border-[var(--border)] rounded-xl shadow-2xl w-full max-w-4xl max-h-[88vh] flex flex-col overflow-hidden text-[var(--text-primary)]'
      }>

        {isTab ? (
          <div className="space-y-4">
            <div className="flex items-center gap-2 text-xs font-semibold pb-1 select-none text-[var(--text-muted)]">
              <button
                type="button"
                onClick={onClose}
                className="hover:underline transition-colors cursor-pointer text-[var(--accent)] font-bold"
              >
                Devices
              </button>
              <span className="font-mono text-[11px] text-[var(--text-muted)]">\</span>
              <span className="font-bold text-[var(--text-primary)]">Recordings</span>
            </div>

            <div className="flex flex-col sm:flex-row sm:items-center justify-between gap-3">
              <div className="flex items-center gap-3 min-w-0">
                <div className="w-9 h-9 rounded-lg flex items-center justify-center bg-[var(--accent-bg)] text-[var(--accent)] border border-[var(--accent-border)] shrink-0">
                  <Film size={18} />
                </div>
                <div className="min-w-0">
                  <div className="flex items-center gap-2">
                    <h2 className="text-sm font-semibold text-[var(--text-primary)] truncate">Remote Control Recordings</h2>
                    <span className="px-2 py-0.5 text-[11px] font-medium tabular-nums rounded-md bg-[var(--bg-surface)] text-[var(--text-muted)] border border-[var(--border)] shrink-0">
                      {filteredRecordings.length}
                    </span>
                  </div>
                  <p className="text-xs text-[var(--text-muted)] mt-0.5 truncate">
                    Encrypted remote sessions with in-browser streaming and direct download
                  </p>
                </div>
              </div>

              <div className="flex items-center gap-2 shrink-0">
                <button
                  type="button"
                  onClick={loadRecordings}
                  className="h-9 px-3.5 flex items-center gap-2 bg-[var(--bg-surface)] border border-[var(--border)] text-[var(--text-primary)] text-xs font-medium rounded-lg hover:bg-[var(--bg-hover)] transition-colors cursor-pointer"
                >
                  <RefreshCw size={14} className={loading ? 'animate-spin' : ''} />
                  <span>Refresh</span>
                </button>
                <button
                  type="button"
                  onClick={onClose}
                  className="h-9 px-3.5 flex items-center gap-2 bg-[var(--bg-surface)] border border-[var(--border)] text-[var(--text-primary)] text-xs font-medium rounded-lg hover:bg-[var(--bg-hover)] transition-colors cursor-pointer"
                >
                  <X size={14} />
                  <span>Back to Devices</span>
                </button>
              </div>
            </div>
          </div>
        ) : (
        <div className="px-6 py-4 border-b border-[var(--border)] flex items-center justify-between bg-[var(--bg-surface)] shrink-0">
          <div className="flex items-center gap-3">
            <div className="w-9 h-9 rounded-lg flex items-center justify-center bg-[var(--accent-bg)] text-[var(--accent)] border border-[var(--accent-border)] shrink-0">
              <Film size={18} />
            </div>
            <div>
              <div className="flex items-center gap-2">
                <h2 className="text-sm font-semibold text-[var(--text-primary)]">Remote Control Recordings</h2>
                <span className="px-2 py-0.5 text-[11px] font-medium tabular-nums rounded-md bg-[var(--bg-hover)] text-[var(--text-muted)] border border-[var(--border)]">
                  {filteredRecordings.length}
                </span>
              </div>
              <p className="text-xs text-[var(--text-muted)] mt-0.5">
                Encrypted remote sessions with in-browser streaming and direct download
              </p>
            </div>
          </div>

          <div className="flex items-center gap-1.5">
            <button
              onClick={loadRecordings}
              title="Refresh"
              className="p-2 rounded-lg hover:bg-[var(--bg-hover)] text-[var(--text-muted)] hover:text-[var(--text-primary)] transition-colors cursor-pointer"
            >
              <RefreshCw size={15} className={loading ? 'animate-spin' : ''} />
            </button>
            <button
              onClick={onClose}
              title="Close"
              className="p-2 rounded-lg hover:bg-[var(--bg-hover)] text-[var(--text-muted)] hover:text-[var(--text-primary)] transition-colors cursor-pointer"
            >
              <X size={16} />
            </button>
          </div>
        </div>
        )}

        {selectedDevice && (
          <div className="px-6 py-2.5 bg-[var(--bg-app)] border-b border-[var(--border)] flex items-center justify-between gap-4 text-xs shrink-0">
            <div className="flex items-center gap-2 text-[var(--text-muted)] min-w-0">
              <Monitor size={14} className="text-[var(--accent)] shrink-0" />
              <span className="truncate">
                Filtered by device: <strong className="text-[var(--text-primary)] font-medium">{selectedDevice.name || selectedDevice.serial || selectedDevice.id}</strong>
              </span>
            </div>
            <button
              onClick={() => setFilterByDevice(!filterByDevice)}
              className="text-xs font-medium text-[var(--accent)] hover:underline shrink-0 cursor-pointer"
            >
              {filterByDevice ? 'Show all organization recordings' : 'Filter by this device only'}
            </button>
          </div>
        )}

        {activeRecording && (
          <div className="bg-[var(--bg-app)] border-b border-[var(--border)] p-4 flex flex-col items-center shrink-0">
            <div className="w-full max-w-4xl flex items-center justify-between pb-2.5 text-xs text-[var(--text-muted)]">
              <div className="flex items-center gap-2 min-w-0">
                <span className="w-2 h-2 rounded-full bg-emerald-500 shrink-0" />
                <span className="font-semibold text-[var(--text-primary)] truncate">{activeRecording.device}</span>
                <span className="opacity-40">·</span>
                <span className="truncate">{activeRecording.technician}</span>
                <span className="opacity-40">·</span>
                <span className="tabular-nums shrink-0">{formatDateTime(activeRecording.createdOn)}</span>
              </div>
              <div className="flex items-center gap-2 shrink-0">
                <a
                  href={activeRecording.downloadUrl}
                  download
                  className="px-2.5 py-1 rounded-md border border-[var(--border)] bg-[var(--bg-surface)] hover:bg-[var(--bg-hover)] text-[var(--text-primary)] flex items-center gap-1.5 transition-colors cursor-pointer text-xs"
                >
                  <Download size={13} />
                  <span>Download</span>
                </a>
                <button
                  onClick={() => setActiveRecording(null)}
                  className="p-1.5 rounded-md hover:bg-[var(--bg-hover)] text-[var(--text-muted)] hover:text-[var(--text-primary)] transition-colors cursor-pointer"
                  title="Close Player"
                >
                  <X size={15} />
                </button>
              </div>
            </div>

            <div className="relative w-full max-w-4xl bg-black rounded-lg overflow-hidden border border-[var(--border)]">
              <video
                ref={videoRef}
                src={activeRecording.streamUrl}
                autoPlay
                className="w-full h-auto max-h-[48vh] object-contain bg-black"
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

              <div className="bg-[var(--bg-surface)] border-t border-[var(--border)] px-4 py-2.5 flex items-center justify-between gap-4 text-xs text-[var(--text-primary)]">
                <div className="flex items-center gap-2.5">
                  <button
                    onClick={togglePlay}
                    className="w-7 h-7 rounded-full flex items-center justify-center bg-[var(--accent)] text-[var(--accent-fg)] hover:opacity-90 transition-opacity cursor-pointer"
                  >
                    {isPlaying ? <Pause size={13} /> : <Play size={13} className="ml-0.5" />}
                  </button>

                  <button
                    onClick={() => {
                      if (videoRef.current) {
                        videoRef.current.currentTime = 0;
                      }
                    }}
                    title="Restart"
                    className="p-1 text-[var(--text-muted)] hover:text-[var(--text-primary)] cursor-pointer"
                  >
                    <RotateCcw size={14} />
                  </button>

                  <div className="text-[11px] font-mono tabular-nums text-[var(--text-muted)]">
                    {formatTime(currentTime)} / {formatTime(duration)}
                  </div>
                </div>

                <div className="flex-1 flex items-center">
                  <input
                    type="range"
                    min={0}
                    max={duration || 100}
                    step={0.1}
                    value={currentTime}
                    onChange={handleSeek}
                    className="w-full h-1.5 bg-[var(--bg-hover)] rounded-lg appearance-none cursor-pointer accent-[var(--accent)]"
                  />
                </div>

                <div className="flex items-center gap-2">
                  <div className="flex items-center bg-[var(--bg-app)] border border-[var(--border)] rounded-md p-0.5 text-[11px]">
                    {[0.5, 1, 1.5, 2].map((rate) => (
                      <button
                        key={rate}
                        onClick={() => handleSpeedChange(rate)}
                        className={`px-1.5 py-0.5 rounded transition-colors cursor-pointer ${
                          playbackRate === rate
                            ? 'bg-[var(--accent)] text-[var(--accent-fg)] font-semibold'
                            : 'text-[var(--text-muted)] hover:text-[var(--text-primary)]'
                        }`}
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
                    className="p-1 text-[var(--text-muted)] hover:text-[var(--text-primary)] cursor-pointer"
                  >
                    {isMuted ? <VolumeX size={15} /> : <Volume2 size={15} />}
                  </button>

                  <button
                    onClick={toggleFullscreen}
                    title="Fullscreen"
                    className="p-1 text-[var(--text-muted)] hover:text-[var(--text-primary)] cursor-pointer"
                  >
                    <Maximize2 size={15} />
                  </button>
                </div>
              </div>
            </div>
          </div>
        )}

        {!isTab && (
          <div className="px-6 py-3 border-b border-[var(--border)] bg-[var(--bg-surface)] flex items-center gap-3 shrink-0">
            <div className="relative flex-1">
              <Search size={14} className="absolute left-3 top-1/2 -translate-y-1/2 text-[var(--text-muted)]" />
              <input
                type="text"
                placeholder="Search by device name, serial, or technician..."
                value={searchQuery}
                onChange={(e) => setSearchQuery(e.target.value)}
                className="w-full pl-9 pr-4 py-2 text-xs bg-[var(--bg-app)] border border-[var(--border)] rounded-lg focus:outline-none focus:border-[var(--accent)] text-[var(--text-primary)] placeholder:text-[var(--text-muted)] transition-colors"
              />
            </div>
          </div>
        )}

        <div className={isTab
          ? 'bg-[var(--bg-surface)] border border-[var(--border)] rounded-lg overflow-hidden'
          : 'flex-1 overflow-y-auto px-6 py-4 bg-[var(--bg-app)]'
        }>
          {isTab && (
            <div className="px-4 py-3 border-b border-[var(--border)] bg-[var(--bg-surface)] flex items-center gap-3">
              <div className="relative flex-1 max-w-md">
                <Search size={14} className="absolute left-3 top-1/2 -translate-y-1/2 text-[var(--text-muted)]" />
                <input
                  type="text"
                  placeholder="Search by device name, serial, or technician..."
                  value={searchQuery}
                  onChange={(e) => setSearchQuery(e.target.value)}
                  className="w-full pl-9 pr-4 py-2 text-xs bg-[var(--bg-app)] border border-[var(--border)] rounded-lg focus:outline-none focus:border-[var(--accent)] text-[var(--text-primary)] placeholder:text-[var(--text-muted)] transition-colors"
                />
              </div>
              <span className="ml-auto hidden sm:flex items-center gap-1.5 text-[11px] text-[var(--text-muted)]">
                <HardDrive size={12} />
                <span>Encrypted at rest with AES-256 (60-day auto-retention)</span>
              </span>
            </div>
          )}
          {error && (
            <div className="mb-3 p-3 bg-red-500/10 border border-red-500/20 rounded-lg flex items-center gap-2 text-xs text-red-400">
              <AlertCircle size={15} className="shrink-0" />
              <span>{error}</span>
            </div>
          )}

          {loading ? (
            <div className="py-16 flex flex-col items-center justify-center gap-2.5 text-[var(--text-muted)]">
              <RefreshCw size={22} className="animate-spin text-[var(--accent)]" />
              <span className="text-xs">Loading encrypted recordings...</span>
            </div>
          ) : filteredRecordings.length === 0 ? (
            <div className="py-16 text-center space-y-2.5">
              <div className="w-11 h-11 rounded-xl bg-[var(--bg-surface)] border border-[var(--border)] flex items-center justify-center mx-auto text-[var(--text-muted)]">
                <Film size={20} />
              </div>
              <h3 className="text-sm font-medium text-[var(--text-primary)]">No session recordings found</h3>
              <p className="text-xs text-[var(--text-muted)] max-w-sm mx-auto leading-relaxed">
                {searchQuery
                  ? 'No recordings match your current search query.'
                  : 'Session recordings will automatically appear here once remote control sessions take place with recording enabled.'}
              </p>
            </div>
          ) : (
            <div className="border border-[var(--border)] rounded-lg overflow-hidden divide-y divide-[var(--border)] bg-[var(--bg-surface)]">
              {filteredRecordings.map((rec, index) => {
                const isCurrentlyPlaying = activeRecording?.fileName === rec.fileName;
                return (
                  <div
                    key={`${rec.fileName}-${index}`}
                    className={`px-4 py-3.5 flex items-center justify-between gap-4 transition-colors ${
                      isCurrentlyPlaying
                        ? 'bg-[var(--accent-bg)] border-l-2 border-l-[var(--accent)]'
                        : 'hover:bg-[var(--bg-hover)]'
                    }`}
                  >
                    <div className="flex items-center gap-3.5 min-w-0">
                      <div
                        className={`w-9 h-9 rounded-lg flex items-center justify-center shrink-0 border ${
                          isCurrentlyPlaying
                            ? 'bg-[var(--accent)] text-[var(--accent-fg)] border-transparent'
                            : 'bg-[var(--bg-app)] text-[var(--text-muted)] border-[var(--border)]'
                        }`}
                      >
                        <Film size={16} />
                      </div>

                      <div className="min-w-0">
                        <div className="flex items-center gap-2">
                          <span className="text-xs font-semibold text-[var(--text-primary)] truncate">
                            {rec.device}
                          </span>
                          <span className="px-1.5 py-0.5 text-[10px] font-mono tabular-nums rounded bg-[var(--bg-app)] text-[var(--text-muted)] border border-[var(--border)] shrink-0">
                            {formatFileSize(rec.size)}
                          </span>
                        </div>

                        <div className="flex items-center gap-2.5 mt-1 text-[11px] text-[var(--text-muted)]">
                          <span className="flex items-center gap-1 tabular-nums">
                            <Clock size={11} />
                            <span>{formatDateTime(rec.createdOn)}</span>
                          </span>
                          <span className="opacity-40">·</span>
                          <span className="flex items-center gap-1 truncate">
                            <User size={11} />
                            <span>Technician: <strong className="text-[var(--text-primary)] font-medium">{rec.technician}</strong></span>
                          </span>
                        </div>
                      </div>
                    </div>

                    <div className="flex items-center gap-2 shrink-0">
                      {rec.isLegacy || rec.playable === false ? (
                        <span
                          title="Legacy recording format — playback is no longer supported"
                          className="px-3 py-1.5 rounded-md text-xs font-medium text-[var(--text-muted)] border border-[var(--border)] bg-[var(--bg-app)] cursor-not-allowed"
                        >
                          Legacy
                        </span>
                      ) : (
                        <>
                          <button
                            onClick={() => handlePlayVideo(rec)}
                            className={`px-3 py-1.5 rounded-md text-xs font-medium flex items-center gap-1.5 transition-colors cursor-pointer ${
                              isCurrentlyPlaying
                                ? 'bg-[var(--accent)] text-[var(--accent-fg)]'
                                : 'bg-[var(--accent-bg)] text-[var(--accent)] border border-[var(--accent-border)] hover:opacity-90'
                            }`}
                          >
                            <Play size={12} className="fill-current" />
                            <span>{isCurrentlyPlaying ? 'Playing' : 'Play'}</span>
                          </button>

                          <a
                            href={rec.downloadUrl}
                            download
                            title="Download Decrypted WebM"
                            className="p-1.5 rounded-md border border-[var(--border)] bg-[var(--bg-app)] hover:bg-[var(--bg-hover)] text-[var(--text-muted)] hover:text-[var(--text-primary)] transition-colors cursor-pointer"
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

        {!isTab && (
          <div className="px-6 py-3 border-t border-[var(--border)] bg-[var(--bg-surface)] flex items-center justify-between text-xs text-[var(--text-muted)] shrink-0">
            <span className="flex items-center gap-1.5">
              <HardDrive size={13} />
              <span>Encrypted at rest with AES-256 (60-day auto-retention)</span>
            </span>
            <button
              onClick={onClose}
              className="px-3.5 py-1.5 text-xs font-medium rounded-lg border border-[var(--border)] bg-[var(--bg-app)] hover:bg-[var(--bg-hover)] text-[var(--text-primary)] transition-colors cursor-pointer"
            >
              Close
            </button>
          </div>
        )}
      </div>
  );

  if (isTab) {
    return content;
  }

  return (
    <div className="fixed inset-0 z-50 flex items-center justify-center p-4 bg-black/60 backdrop-blur-xs animate-in fade-in duration-150">
      {content}
    </div>
  );
}
