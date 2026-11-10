/**
 * CO-1 · GDPR / CCPA Privacy Consent Banner
 *
 * Displays once per browser session (persisted in localStorage) and links to
 * the privacy-policy page. Dismissal is tracked so the banner never re-appears
 * after the user explicitly accepts.
 */
import { useState } from 'react';
import { ShieldCheck, X } from 'lucide-react';

export function PrivacyBanner() {
  const [accepted, setAccepted] = useState<boolean>(
    () => localStorage.getItem('privacy_accepted') === 'true'
  );

  if (accepted) return null;

  const handleAccept = () => {
    localStorage.setItem('privacy_accepted', 'true');
    setAccepted(true);
  };

  return (
    <div
      id="privacy-consent-banner"
      role="dialog"
      aria-labelledby="privacy-banner-title"
      aria-describedby="privacy-banner-desc"
      className="fixed bottom-0 left-0 right-0 z-[9999] border-t shadow-2xl backdrop-blur-sm"
      style={{
        backgroundColor: 'var(--bg-surface)',
        borderColor: 'var(--border)',
      }}
    >
      <div className="max-w-7xl mx-auto flex flex-col sm:flex-row items-start sm:items-center gap-4 px-4 py-4">
        {/* Icon */}
        <div
          className="w-9 h-9 rounded-lg flex-shrink-0 flex items-center justify-center"
          style={{ backgroundColor: 'rgba(99,102,241,0.12)', color: '#6366f1' }}
          aria-hidden="true"
        >
          <ShieldCheck size={18} />
        </div>

        {/* Text */}
        <div className="flex-1 min-w-0">
          <p
            id="privacy-banner-title"
            className="text-xs font-semibold"
            style={{ color: 'var(--text-primary)' }}
          >
            Cookie &amp; Privacy Notice
          </p>
          <p
            id="privacy-banner-desc"
            className="text-xs mt-0.5 leading-relaxed"
            style={{ color: 'var(--text-muted)' }}
          >
            Zepwire uses essential cookies for authentication and session management. No
            third-party tracking cookies are used. By continuing you agree to our{' '}
            <a
              href="#/privacy-policy"
              className="underline font-medium"
              style={{ color: '#6366f1' }}
              aria-label="Read Zepwire Privacy Policy"
            >
              Privacy Policy
            </a>
            . EU/CA residents may request data deletion via our{' '}
            <a
              href="#/data-deletion-request"
              className="underline font-medium"
              style={{ color: '#6366f1' }}
              aria-label="Submit a data deletion request"
            >
              deletion request form
            </a>
            .
          </p>
        </div>

        {/* Actions */}
        <div className="flex items-center gap-2 flex-shrink-0">
          <button
            id="privacy-accept-btn"
            type="button"
            onClick={handleAccept}
            className="px-4 py-1.5 rounded text-xs font-bold transition-opacity hover:opacity-90 active:opacity-75"
            style={{ backgroundColor: '#6366f1', color: '#fff' }}
            aria-label="Accept privacy notice and close banner"
          >
            Accept &amp; Close
          </button>
          <button
            type="button"
            onClick={handleAccept}
            className="p-1 rounded hover:opacity-70 transition-opacity"
            style={{ color: 'var(--text-muted)' }}
            aria-label="Dismiss privacy banner"
          >
            <X size={16} />
          </button>
        </div>
      </div>
    </div>
  );
}

export default PrivacyBanner;
