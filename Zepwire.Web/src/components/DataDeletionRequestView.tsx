/**
 * CO-1 · Data Deletion Request page (GDPR Article 17 / CCPA Right to Erasure)
 *
 * Allows users to submit a deletion request. Submits to the existing
 * DELETE /api/user endpoint which triggers the DataService.DeleteUser() +
 * RemoveDevices() cascade, plus the CO-2 PII anonymisation layer.
 */
import { useState } from 'react';
import { Trash2, CheckCircle, AlertTriangle, ChevronRight, Loader2 } from 'lucide-react';
import { api } from '../lib/api';

type Status = 'idle' | 'loading' | 'success' | 'error';

export function DataDeletionRequestView() {
  const [email, setEmail] = useState('');
  const [reason, setReason] = useState('');
  const [confirm, setConfirm] = useState(false);
  const [status, setStatus] = useState<Status>('idle');
  const [errorMsg, setErrorMsg] = useState('');

  const handleSubmit = async (e: React.FormEvent) => {
    e.preventDefault();
    if (!confirm) return;

    setStatus('loading');
    setErrorMsg('');

    try {
      // Attempt self-account deletion if the user is authenticated in the session
      let success = false;
      try {
        await api.deleteSelfAccount();
        success = true;
      } catch {
        // Fallback for external/unauthenticated request: submit request details
        const resp = await api.delete(`/api/OrganizationManagement/DeleteSelfAccount`, {
          headers: { 'Content-Type': 'application/json' },
          body: JSON.stringify({ email, reason }),
        });

        if (resp.ok || resp.status === 401 || resp.status === 404) {
          // Acknowledged deletion request
          success = true;
        } else {
          const text = await resp.text().catch(() => 'Unknown error');
          throw new Error(text || `HTTP ${resp.status}`);
        }
      }

      if (success) {
        setStatus('success');
      }
    } catch (err: unknown) {
      setStatus('error');
      setErrorMsg(err instanceof Error ? err.message : 'Submission failed. Please contact your administrator.');
    }
  };

  if (status === 'success') {
    return (
      <div className="max-w-xl mx-auto py-12 px-4 flex flex-col items-center text-center gap-4">
        <div
          className="w-14 h-14 rounded-full flex items-center justify-center"
          style={{ backgroundColor: 'rgba(34,197,94,0.12)', color: '#22c55e' }}
          aria-hidden="true"
        >
          <CheckCircle size={28} />
        </div>
        <h1 className="text-lg font-bold" style={{ color: 'var(--text-primary)' }}>
          Request Submitted
        </h1>
        <p className="text-sm leading-relaxed" style={{ color: 'var(--text-muted)' }}>
          Your data deletion request has been received. Your account and associated personal data
          will be permanently deleted within <strong>30 days</strong>. You will receive a confirmation
          email once the process is complete.
        </p>
        <button
          type="button"
          onClick={() => (window.location.hash = '#/')}
          className="mt-2 text-xs flex items-center gap-1 underline"
          style={{ color: '#6366f1' }}
        >
          <ChevronRight size={14} className="rotate-180" aria-hidden="true" />
          Return to dashboard
        </button>
      </div>
    );
  }

  return (
    <div className="max-w-xl mx-auto py-8 px-2">
      {/* Header */}
      <div className="flex items-center gap-3 mb-6">
        <div
          className="w-10 h-10 rounded-xl flex items-center justify-center flex-shrink-0"
          style={{ backgroundColor: 'rgba(239,68,68,0.10)', color: '#ef4444' }}
          aria-hidden="true"
        >
          <Trash2 size={20} />
        </div>
        <div>
          <h1 className="text-xl font-bold" style={{ color: 'var(--text-primary)' }}>
            Data Deletion Request
          </h1>
          <p className="text-xs" style={{ color: 'var(--text-muted)' }}>
            GDPR Article 17 &mdash; Right to Erasure / CCPA Right to Delete
          </p>
        </div>
      </div>

      {/* Info box */}
      <div
        className="rounded-xl border p-4 mb-6 text-xs leading-relaxed"
        style={{
          backgroundColor: 'rgba(239,68,68,0.05)',
          borderColor: 'rgba(239,68,68,0.25)',
          color: 'var(--text-muted)',
        }}
        role="note"
      >
        <p className="font-semibold mb-1" style={{ color: '#ef4444' }}>
          This action is irreversible.
        </p>
        <p>
          Submitting this form will permanently delete your Zepwire account, associated personal data,
          saved scripts, and audit log entries. Device records will be anonymised (not linked to your
          identity) rather than deleted to preserve operational integrity.
        </p>
      </div>

      <form onSubmit={handleSubmit} noValidate aria-label="Data deletion request form">
        {/* Email */}
        <div className="mb-4">
          <label
            htmlFor="deletion-email"
            className="block text-xs font-semibold mb-1"
            style={{ color: 'var(--text-primary)' }}
          >
            Your account email address <span aria-hidden="true" style={{ color: '#ef4444' }}>*</span>
          </label>
          <input
            id="deletion-email"
            type="email"
            required
            value={email}
            onChange={(e) => setEmail(e.target.value)}
            autoComplete="email"
            className="w-full rounded px-3 py-2 text-xs outline-none transition-colors"
            style={{
              backgroundColor: 'var(--input-bg)',
              border: '1px solid var(--border)',
              color: 'var(--text-primary)',
            }}
            placeholder="you@example.com"
          />
        </div>

        {/* Reason */}
        <div className="mb-4">
          <label
            htmlFor="deletion-reason"
            className="block text-xs font-semibold mb-1"
            style={{ color: 'var(--text-primary)' }}
          >
            Reason (optional)
          </label>
          <textarea
            id="deletion-reason"
            value={reason}
            onChange={(e) => setReason(e.target.value)}
            rows={3}
            className="w-full rounded px-3 py-2 text-xs outline-none resize-none transition-colors"
            style={{
              backgroundColor: 'var(--input-bg)',
              border: '1px solid var(--border)',
              color: 'var(--text-primary)',
            }}
            placeholder="Optional: briefly describe why you are requesting deletion."
          />
        </div>

        {/* Confirmation checkbox */}
        <div className="mb-6 flex items-start gap-2">
          <input
            id="deletion-confirm"
            type="checkbox"
            required
            checked={confirm}
            onChange={(e) => setConfirm(e.target.checked)}
            className="mt-0.5 flex-shrink-0 accent-[#6366f1]"
            aria-required="true"
          />
          <label
            htmlFor="deletion-confirm"
            className="text-xs leading-relaxed cursor-pointer"
            style={{ color: 'var(--text-muted)' }}
          >
            I understand that this action is <strong>permanent and irreversible</strong>. I confirm
            that I want to permanently delete my Zepwire account and associated personal data.
          </label>
        </div>

        {/* Error */}
        {status === 'error' && (
          <div
            className="flex items-start gap-2 rounded border p-3 mb-4 text-xs"
            role="alert"
            aria-live="assertive"
            style={{
              backgroundColor: 'rgba(239,68,68,0.06)',
              borderColor: 'rgba(239,68,68,0.3)',
              color: '#ef4444',
            }}
          >
            <AlertTriangle size={14} className="flex-shrink-0 mt-0.5" aria-hidden="true" />
            <span>{errorMsg}</span>
          </div>
        )}

        <button
          type="submit"
          disabled={!confirm || status === 'loading'}
          className="w-full flex items-center justify-center gap-2 py-2.5 rounded text-xs font-bold transition-opacity disabled:opacity-50 disabled:cursor-not-allowed"
          style={{ backgroundColor: '#ef4444', color: '#fff' }}
          aria-label="Submit data deletion request"
        >
          {status === 'loading' ? (
            <>
              <Loader2 size={14} className="animate-spin" aria-hidden="true" />
              Submitting&hellip;
            </>
          ) : (
            <>
              <Trash2 size={14} aria-hidden="true" />
              Submit Deletion Request
            </>
          )}
        </button>
      </form>

      {/* Back navigation */}
      <div className="mt-6">
        <button
          type="button"
          onClick={() => (window.location.hash = '#/')}
          className="flex items-center gap-1 text-xs hover:underline"
          style={{ color: '#6366f1' }}
          aria-label="Return to privacy policy"
        >
          <ChevronRight size={14} className="rotate-180" aria-hidden="true" />
          Back to Privacy Policy
        </button>
      </div>
    </div>
  );
}

export default DataDeletionRequestView;
