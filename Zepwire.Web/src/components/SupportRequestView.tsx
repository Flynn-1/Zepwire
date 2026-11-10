/* Legacy lint rules disabled for legacy code (pragmatic scoping) */
/* eslint-disable @typescript-eslint/no-explicit-any */
/* eslint-disable @typescript-eslint/no-unused-vars */
 
 
 
 
 

import React, { useState } from 'react';
import { ShieldAlert, AlertCircle, CheckCircle2 } from 'lucide-react';
import { api } from '../lib/api';

interface SupportRequestViewProps {
  deviceId: string;
}

export default function SupportRequestView({ deviceId }: SupportRequestViewProps) {
  const [name, setName] = useState('');
  const [email, setEmail] = useState('');
  const [phone, setPhone] = useState('');
  const [chatResponseOk, setChatResponseOk] = useState(true);
  const [message, setMessage] = useState('');

  const [isSubmitting, setIsSubmitting] = useState(false);
  const [success, setSuccess] = useState(false);
  const [error, setError] = useState<string | null>(null);

  const handleSubmit = async (e: React.FormEvent) => {
    e.preventDefault();
    setError(null);
    setIsSubmitting(true);

    try {
      // POST to the new public support endpoint
      const res = await fetch(`/api/PublicSupport/${encodeURIComponent(deviceId)}`, {
        method: 'POST',
        headers: { 'Content-Type': 'application/json' },
        body: JSON.stringify({
          name,
          email,
          phone,
          chatResponseOk,
          message
        })
      });

      if (!res.ok) {
        const text = await res.text();
        throw new Error(text || 'Failed to submit support request.');
      }

      setSuccess(true);
    } catch (err: any) {
      setError(err.message || 'An unexpected error occurred.');
    } finally {
      setIsSubmitting(false);
    }
  };

  if (!deviceId) {
    return (
      <div className="flex flex-col items-center justify-center min-h-screen bg-slate-50 p-6 text-center">
        <ShieldAlert size={48} className="text-slate-300 mb-4" />
        <h2 className="text-xl font-bold text-slate-800 tracking-tight">Invalid Request</h2>
        <p className="text-sm text-slate-500 mt-2">Device ID is missing. Please use a valid shortcut to the support page.</p>
      </div>
    );
  }

  return (
    <div className="min-h-screen bg-slate-50 flex items-center justify-center p-4">
      <div className="bg-white max-w-lg w-full rounded-2xl shadow-xl overflow-hidden border border-slate-200">
        <div className="bg-slate-900 px-6 py-8 text-center text-white">
          <h2 className="text-2xl font-bold tracking-tight">Get Support</h2>
          <p className="text-slate-400 mt-2 text-sm">Fill out the form below and an IT administrator will assist you.</p>
        </div>

        <div className="p-6">
          {success ? (
            <div className="text-center py-8">
              <CheckCircle2 size={48} className="text-emerald-500 mx-auto mb-4" />
              <h3 className="text-xl font-bold text-slate-900 tracking-tight">Request Submitted</h3>
              <p className="text-slate-500 mt-2 text-sm">We got it! Someone will contact you soon.</p>
            </div>
          ) : (
            <form onSubmit={handleSubmit} className="space-y-4">
              {error && (
                <div className="bg-rose-50 border border-rose-200 text-rose-600 p-3 rounded flex items-start gap-2 text-sm">
                  <AlertCircle size={16} className="mt-0.5 shrink-0" />
                  <span>{error}</span>
                </div>
              )}

              <div className="space-y-1">
                <label className="block text-[10px] font-bold font-mono text-slate-500 uppercase">Name</label>
                <input
                  type="text"
                  required
                  placeholder="Please enter your name"
                  className="w-full bg-slate-50 border border-slate-200 rounded px-3 py-2 text-sm text-slate-900 focus:ring-1 focus:ring-slate-950 outline-none"
                  value={name}
                  onChange={(e) => setName(e.target.value)}
                />
              </div>

              <div className="space-y-1">
                <label className="block text-[10px] font-bold font-mono text-slate-500 uppercase">Email</label>
                <input
                  type="email"
                  required
                  placeholder="Please enter your email"
                  className="w-full bg-slate-50 border border-slate-200 rounded px-3 py-2 text-sm text-slate-900 focus:ring-1 focus:ring-slate-950 outline-none"
                  value={email}
                  onChange={(e) => setEmail(e.target.value)}
                />
              </div>

              <div className="space-y-1">
                <label className="block text-[10px] font-bold font-mono text-slate-500 uppercase">Phone (Optional)</label>
                <input
                  type="tel"
                  placeholder="Please enter your phone number"
                  className="w-full bg-slate-50 border border-slate-200 rounded px-3 py-2 text-sm text-slate-900 focus:ring-1 focus:ring-slate-950 outline-none"
                  value={phone}
                  onChange={(e) => setPhone(e.target.value)}
                />
              </div>

              <div className="space-y-1">
                <label className="block text-[10px] font-bold font-mono text-slate-500 uppercase">Message</label>
                <textarea
                  required
                  placeholder="Describe the issue you are experiencing..."
                  className="w-full h-24 bg-slate-50 border border-slate-200 rounded px-3 py-2 text-sm text-slate-900 focus:ring-1 focus:ring-slate-950 outline-none"
                  value={message}
                  onChange={(e) => setMessage(e.target.value)}
                />
              </div>

              <div className="flex items-center gap-2 pt-2 pb-4">
                <input 
                  type="checkbox"
                  id="chat-ok"
                  checked={chatResponseOk}
                  onChange={(e) => setChatResponseOk(e.target.checked)}
                  className="rounded border-slate-300 text-slate-900 focus:ring-slate-900"
                />
                <label htmlFor="chat-ok" className="text-sm text-slate-700 cursor-pointer select-none">
                  Chat Response OK?
                </label>
              </div>

              <button
                type="submit"
                disabled={isSubmitting}
                className="w-full flex justify-center items-center py-2.5 px-4 bg-slate-900 hover:bg-slate-800 disabled:opacity-50 text-white text-sm font-bold rounded transition-colors"
              >
                {isSubmitting ? 'Submitting...' : 'Submit Support Request'}
              </button>
            </form>
          )}
        </div>
      </div>
    </div>
  );
}



