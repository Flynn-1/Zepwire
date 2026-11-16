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
      aria-label="Server announcement"
      className={`w-full relative overflow-hidden transition-colors duration-200 ${className}`}
      style={{
        backgroundColor: 'var(--bg-surface)',
        borderBottom: '1px solid var(--border)',
      }}
    >
      <div className="max-w-7xl mx-auto px-4 py-2 sm:px-6 flex items-center justify-between gap-3 text-xs">
        <div className="flex items-center gap-2.5 min-w-0 flex-1">
          <div
            className="inline-flex items-center gap-1.5 px-2 py-0.5 rounded-md font-mono font-medium text-[11px] border shrink-0"
            style={{
              backgroundColor: 'var(--accent-bg)',
              borderColor: 'var(--accent-border)',
              color: 'var(--text-primary)',
            }}
          >
            <Megaphone size={12} aria-hidden="true" />
            <span>Notice</span>
          </div>

          <p className="font-sans text-xs font-normal truncate" style={{ color: 'var(--text-primary)' }}>
            {message}
          </p>
        </div>

        <button
          type="button"
          onClick={handleDismiss}
          aria-label="Dismiss announcement"
          className="p-1 rounded-md hover:bg-[var(--bg-hover)] transition-colors shrink-0 cursor-pointer"
          style={{ color: 'var(--text-muted)' }}
        >
          <X size={14} aria-hidden="true" />
        </button>
      </div>
    </aside>
  );
}
