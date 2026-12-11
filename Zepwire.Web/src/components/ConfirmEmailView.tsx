/* Legacy lint rules disabled for legacy code (pragmatic scoping) */
/* eslint-disable @typescript-eslint/no-explicit-any */

import { useEffect, useRef, useState } from 'react';
import { MailCheck, MailWarning, CheckCircle2, AlertTriangle, LoaderCircle } from 'lucide-react';
import { api } from '../lib/api';

type ConfirmStatus = 'confirming' | 'success' | 'error' | 'missing-params';

interface ConfirmEmailViewProps {
  email?: string;
  token?: string;
}

export default function ConfirmEmailView({ email, token }: ConfirmEmailViewProps) {
  const [status, setStatus] = useState<ConfirmStatus>(() =>
    email && token ? 'confirming' : 'missing-params',
  );
  const [error, setError] = useState<string | null>(null);
  const startedRef = useRef(false);

  useEffect(() => {
    if (!email || !token || startedRef.current) return;
    startedRef.current = true;

    let cancelled = false;
    (async () => {
      try {
        await api.confirmEmail(email, token);
        if (!cancelled) setStatus('success');
      } catch (err: any) {
        if (!cancelled) {
          setError(err?.message || 'Invalid or expired confirmation token.');
          setStatus('error');
        }
      }
    })();

    return () => {
      cancelled = true;
    };
  }, [email, token]);

  const handleGoToLogin = () => {
    window.location.hash = '#/login';
  };

  return (
    <div className="min-h-dvh bg-slate-50 flex items-center justify-center p-4">
      <div className="bg-white max-w-md w-full rounded-2xl shadow-xl overflow-hidden border border-slate-200">
        <div className="bg-slate-900 px-6 py-8 text-center text-white">
          <MailCheck size={48} className="mx-auto mb-4 text-slate-300" />
          <h2 className="text-2xl font-bold tracking-tight">Confirm Your Email</h2>
          <p className="text-slate-400 mt-2 text-sm">Verify your email address to activate your Zepwire account.</p>
        </div>

        <div className="p-6 text-center space-y-6" role="status" aria-live="polite">
          {status === 'confirming' && (
            <div className="space-y-4">
              <LoaderCircle size={48} className="text-indigo-600 mx-auto animate-spin" />
              <div>
                <h3 className="text-xl font-bold text-slate-900">Confirming your email…</h3>
                <p className="text-slate-500 text-sm mt-2">Please wait while we verify your confirmation link.</p>
              </div>
            </div>
          )}

          {status === 'success' && (
            <div className="space-y-4">
              <CheckCircle2 size={48} className="text-emerald-500 mx-auto" />
              <div>
                <h3 className="text-xl font-bold text-slate-900">Email confirmed!</h3>
                <p className="text-slate-500 text-sm mt-2">
                  Your email has been confirmed successfully. You may now sign in to your account.
                </p>
              </div>
              <button
                onClick={handleGoToLogin}
                className="w-full py-2.5 bg-slate-900 hover:bg-slate-800 text-white font-bold rounded text-sm transition-colors"
              >
                Go to Sign In
              </button>
            </div>
          )}

          {status === 'missing-params' && (
            <div className="space-y-4">
              <MailWarning size={48} className="text-amber-500 mx-auto" />
              <div>
                <h3 className="text-xl font-bold text-slate-900">Confirmation link incomplete</h3>
                <p className="text-slate-500 text-sm mt-2">
                  This page needs the email and token from your confirmation email. Please open the full link
                  from your inbox, or register again to receive a new confirmation email.
                </p>
              </div>
              <button
                onClick={handleGoToLogin}
                className="w-full py-2.5 bg-slate-900 hover:bg-slate-800 text-white font-bold rounded text-sm transition-colors"
              >
                Go to Sign In
              </button>
            </div>
          )}

          {status === 'error' && (
            <div className="space-y-4">
              <AlertTriangle size={48} className="text-rose-500 mx-auto" />
              <div>
                <h3 className="text-xl font-bold text-slate-900">Confirmation failed</h3>
                <p className="text-slate-500 text-sm mt-2">
                  {error || 'Invalid or expired confirmation token.'}
                </p>
                <p className="text-slate-500 text-sm mt-2">
                  The link may have expired or already been used. Please sign in to check your account, or
                  register again to receive a new confirmation email.
                </p>
              </div>
              <button
                onClick={handleGoToLogin}
                className="w-full py-2.5 bg-slate-900 hover:bg-slate-800 text-white font-bold rounded text-sm transition-colors"
              >
                Go to Sign In
              </button>
            </div>
          )}
        </div>
      </div>
    </div>
  );
}
