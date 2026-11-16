/**
 * @license
 * SPDX-License-Identifier: Apache-2.0
 */

import React from 'react';
import { ShieldAlert, ArrowLeft } from 'lucide-react';

interface ForbiddenViewProps {
  onReturnToDashboard: () => void;
}

export default function ForbiddenView({ onReturnToDashboard }: ForbiddenViewProps) {
  return (
    <div
      className="min-h-screen flex items-center justify-center px-6 py-12"
      style={{ backgroundColor: 'var(--bg-app)', color: 'var(--text-primary)' }}
    >
      <div
        className="max-w-md w-full text-center rounded-xl border p-8 shadow-xs"
        style={{ backgroundColor: 'var(--bg-surface)', borderColor: 'var(--border)' }}
      >
        <div className="inline-flex items-center justify-center w-12 h-12 rounded-lg bg-rose-500/10 border border-rose-500/20 mb-6">
          <ShieldAlert className="w-6 h-6 text-rose-500" aria-hidden="true" />
        </div>

        <h1 className="text-xl font-semibold tracking-tight font-sans" style={{ color: 'var(--text-primary)' }}>
          403 Access Forbidden
        </h1>

        <p className="mt-2 text-xs leading-relaxed max-w-sm mx-auto" style={{ color: 'var(--text-muted)' }}>
          You do not have permission to view this section. Contact your administrator if you need access.
        </p>

        <div className="mt-6">
          <button
            type="button"
            onClick={onReturnToDashboard}
            className="inline-flex items-center gap-2 px-4 py-2 rounded-lg border transition-colors text-xs font-medium cursor-pointer hover:bg-[var(--bg-hover)]"
            style={{ backgroundColor: 'var(--input-bg)', borderColor: 'var(--border)', color: 'var(--text-primary)' }}
          >
            <ArrowLeft className="w-3.5 h-3.5" aria-hidden="true" />
            Return to Dashboard
          </button>
        </div>
      </div>
    </div>
  );
}
