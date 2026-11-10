import React, { useState } from 'react';
import { Megaphone, X } from 'lucide-react';

interface AnnouncementBannerProps {
  message?: string;
  onDismiss?: () => void;
  className?: string;
}

export default function AnnouncementBanner({
  message,
  onDismiss,
  className = ''
}: AnnouncementBannerProps) {
  const [dismissedMessages, setDismissedMessages] = useState<Record<string, boolean>>({});

  const trimmedMessage = message?.trim() || '';
  const dismissedKey = trimmedMessage ? `zepwire_motd_dismissed_${encodeURIComponent(trimmedMessage)}` : '';
  const isSessionDismissed = Boolean(dismissedKey && typeof window !== 'undefined' && sessionStorage.getItem(dismissedKey) === 'true');
  const isDismissed = !trimmedMessage || dismissedMessages[trimmedMessage] || isSessionDismissed;

  const handleDismiss = () => {
    if (trimmedMessage && dismissedKey) {
      sessionStorage.setItem(dismissedKey, 'true');
      setDismissedMessages(prev => ({ ...prev, [trimmedMessage]: true }));
    }
    onDismiss?.();
  };

  if (!message || !message.trim() || isDismissed) {
    return null;
  }

  return (
    <aside 
      aria-label="Server Announcement"
      className={`w-full relative overflow-hidden transition-all duration-300 ${className}`}
      style={{
        background: 'linear-gradient(90deg, rgba(14, 165, 233, 0.12) 0%, rgba(99, 102, 241, 0.15) 50%, rgba(14, 165, 233, 0.12) 100%)',
        borderBottom: '1px solid rgba(56, 189, 248, 0.25)',
        backdropFilter: 'blur(12px)',
      }}
    >
      <div className="max-w-7xl mx-auto px-4 py-2.5 sm:px-6 flex items-center justify-between gap-3 text-xs">
        <div className="flex items-center gap-2.5 min-w-0 flex-1">
          <div className="inline-flex items-center gap-1.5 px-2 py-0.5 rounded-full bg-sky-500/20 text-sky-400 font-mono font-bold text-[10px] uppercase tracking-wider border border-sky-400/30 shrink-0">
            <Megaphone size={12} className="animate-pulse text-sky-400" />
            <span>Announcement</span>
          </div>

          <p className="font-sans text-xs font-medium text-slate-200 dark:text-slate-100 truncate">
            {message}
          </p>
        </div>

        <button
          type="button"
          onClick={handleDismiss}
          title="Dismiss Announcement"
          className="p-1 rounded-md text-slate-400 hover:text-white hover:bg-white/10 transition-colors shrink-0 cursor-pointer"
        >
          <X size={14} />
        </button>
      </div>
    </aside>
  );
}
