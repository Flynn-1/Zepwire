/* Legacy lint rules disabled for legacy code (pragmatic scoping) */
/* eslint-disable @typescript-eslint/no-explicit-any */
 
 
 
 
 
 

import { useState } from 'react';
import { UserPlus, AlertTriangle, CheckCircle2 } from 'lucide-react';
import { api } from '../lib/api';

interface AcceptInviteViewProps {
  inviteId: string;
  isLoggedIn: boolean;
}

export default function AcceptInviteView({ inviteId, isLoggedIn }: AcceptInviteViewProps) {
  const [isSubmitting, setIsSubmitting] = useState(false);
  const [success, setSuccess] = useState(false);
  const [error, setError] = useState<string | null>(null);

  const handleConfirm = async () => {
    setError(null);
    setIsSubmitting(true);

    try {
      await api.joinOrganization(inviteId);
      setSuccess(true);
    } catch (err: any) {
      setError(err.message || 'Failed to join the organization.');
    } finally {
      setIsSubmitting(false);
    }
  };

  const handleGoToLogin = () => {
    // Basic redirect to login page, preserving the invite URL
    window.location.hash = `#/login?returnUrl=/invite/${encodeURIComponent(inviteId)}`;
  };

  const handleGoDashboard = () => {
    window.location.hash = '#/';
    window.location.reload(); // Reload to fetch new org data
  };

  if (!inviteId) {
    return (
      <div className="flex flex-col items-center justify-center min-h-screen bg-slate-50 p-6 text-center">
        <h2 className="text-xl font-bold text-slate-800">Invalid Invite</h2>
        <p className="text-sm text-slate-500 mt-2">Invitation ID is missing from the request.</p>
      </div>
    );
  }

  return (
    <div className="min-h-screen bg-slate-50 flex items-center justify-center p-4">
      <div className="bg-white max-w-md w-full rounded-2xl shadow-xl overflow-hidden border border-slate-200">
        <div className="bg-slate-900 px-6 py-8 text-center text-white">
          <UserPlus size={48} className="mx-auto mb-4 text-slate-300" />
          <h2 className="text-2xl font-bold tracking-tight">Organization Invite</h2>
          <p className="text-slate-400 mt-2 text-sm">You have been invited to join an organization.</p>
        </div>

        <div className="p-6 text-center space-y-6">
          {success ? (
            <div className="space-y-4">
              <CheckCircle2 size={48} className="text-emerald-500 mx-auto" />
              <div>
                <h3 className="text-xl font-bold text-slate-900">Congratulations!</h3>
                <p className="text-slate-500 text-sm mt-2">You've successfully joined the organization!</p>
              </div>
              <button
                onClick={handleGoDashboard}
                className="w-full py-2.5 bg-slate-900 hover:bg-slate-800 text-white font-bold rounded text-sm transition-colors"
              >
                Go to Dashboard
              </button>
            </div>
          ) : !isLoggedIn ? (
            <div className="space-y-4">
              <p className="text-slate-600 text-sm">
                You must be logged in or create an account to accept this invitation.
              </p>
              <button
                onClick={handleGoToLogin}
                className="w-full py-2.5 bg-indigo-600 hover:bg-indigo-700 text-white font-bold rounded text-sm transition-colors"
              >
                Log In or Register
              </button>
            </div>
          ) : (
            <div className="space-y-6">
              {error && (
                <div className="bg-rose-50 border border-rose-200 text-rose-600 p-3 rounded text-sm">
                  {error}
                </div>
              )}
              
              <div className="bg-amber-50 border border-amber-200 rounded p-4 text-left">
                <div className="flex items-start gap-3">
                  <AlertTriangle className="text-amber-600 shrink-0 mt-0.5" size={20} />
                  <div>
                    <h4 className="font-bold text-amber-900 text-sm">Warning</h4>
                    <p className="text-amber-800 text-xs mt-1 leading-relaxed">
                      You will leave your current organization and lose access to its agents unless someone is able to invite you back in.
                    </p>
                  </div>
                </div>
              </div>

              <p className="text-slate-600 text-sm">
                Are you sure you want to leave your current organization and join this one?
              </p>

              <div className="flex gap-3">
                <button
                  onClick={() => window.location.hash = '#/'}
                  disabled={isSubmitting}
                  className="flex-1 py-2.5 bg-white border border-slate-200 hover:bg-slate-50 text-slate-700 font-bold rounded text-sm transition-colors"
                >
                  Cancel
                </button>
                <button
                  onClick={handleConfirm}
                  disabled={isSubmitting}
                  className="flex-1 py-2.5 bg-rose-600 hover:bg-rose-700 text-white font-bold rounded text-sm transition-colors"
                >
                  {isSubmitting ? 'Joining...' : 'Confirm Join'}
                </button>
              </div>
            </div>
          )}
        </div>
      </div>
    </div>
  );
}



