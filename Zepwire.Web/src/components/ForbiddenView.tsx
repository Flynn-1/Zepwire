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
    <div className="min-h-screen flex items-center justify-center bg-slate-950 px-6 py-12 relative overflow-hidden">
      {/* Decorative ambient background glows */}
      <div className="absolute top-1/4 left-1/4 w-96 h-96 bg-red-900/20 rounded-full blur-3xl animate-pulse"></div>
      <div className="absolute bottom-1/4 right-1/4 w-96 h-96 bg-slate-800/30 rounded-full blur-3xl animate-pulse delay-700"></div>

      <div className="max-w-md w-full text-center z-10">
        <div className="inline-flex items-center justify-center w-24 h-24 rounded-full bg-red-950/40 border border-red-500/30 mb-8 animate-bounce">
          <ShieldAlert className="w-12 h-12 text-red-500" />
        </div>

        <h1 className="text-4xl font-extrabold tracking-tight text-white sm:text-5xl font-mono">
          403 Access Forbidden
        </h1>
        
        <p className="mt-4 text-sm text-slate-400 leading-relaxed max-w-sm mx-auto font-medium">
          Permission issue, Please connect your Administator
        </p>

        <div className="mt-10">
          <button
            onClick={onReturnToDashboard}
            className="inline-flex items-center gap-2 px-5 py-2.5 rounded-lg bg-slate-900 hover:bg-slate-800 border border-slate-800 text-slate-200 hover:text-white transition-all text-xs font-bold font-mono tracking-wider uppercase shadow-lg shadow-black/40"
          >
            <ArrowLeft className="w-4 h-4" />
            Return to Dashboard
          </button>
        </div>
      </div>
    </div>
  );
}
