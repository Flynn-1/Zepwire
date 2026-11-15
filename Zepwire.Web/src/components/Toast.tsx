import React, { createContext, useContext, useState, useCallback, useEffect, useRef } from 'react';
import { Check, AlertCircle, Info, X } from 'lucide-react';

interface ToastMessage {
  id: number;
  message: string;
  type: 'success' | 'error' | 'info';
}

interface ToastContextValue {
  addToast: (opts: { message: string; type?: 'success' | 'error' | 'info' }) => void;
}

const ToastContext = createContext<ToastContextValue | undefined>(undefined);

export const ToastProvider: React.FC<{ children: React.ReactNode }> = ({ children }) => {
  const [toasts, setToasts] = useState<ToastMessage[]>([]);
  const nextId = useRef(0);

  const addToast = useCallback(
    ({ message, type = 'info' }: { message: string; type?: 'success' | 'error' | 'info' }) => {
      const id = nextId.current++;
      setToasts(prev => [...prev, { id, message, type }]);
    },
    [],
  );

  const removeToast = useCallback((id: number) => {
    setToasts(prev => prev.filter(t => t.id !== id));
  }, []);

  // Auto-remove toast after 4 seconds
  useEffect(() => {
    if (toasts.length === 0) return;
    const timer = setTimeout(() => {
      setToasts(prev => prev.slice(1));
    }, 4000);
    return () => clearTimeout(timer);
  }, [toasts]);

  return (
    <ToastContext.Provider value={{ addToast }}>
      {children}
      <div className="fixed bottom-6 right-6 flex flex-col gap-2.5 z-[99999] pointer-events-none max-w-sm w-full px-4 sm:px-0">
        {toasts.map(toast => (
          <div
            key={toast.id}
            className={`px-4 py-3 rounded-xl shadow-2xl text-xs font-semibold font-sans pointer-events-auto transition-colors animate-in slide-in-from-bottom-5 duration-200 flex items-center justify-between gap-3 border ${
              toast.type === 'success'
                ? 'bg-[var(--bg-surface)] text-emerald-500 border-emerald-500/40 backdrop-blur-md'
                : toast.type === 'error'
                ? 'bg-[var(--bg-surface)] text-rose-500 border-rose-500/40 backdrop-blur-md'
                : 'bg-[var(--bg-surface)] text-[var(--text-primary)] border-[var(--border)] backdrop-blur-md'
            }`}
          >
            <div className="flex items-center gap-2.5 truncate">
              {toast.type === 'success' && <Check size={16} className="text-emerald-500 shrink-0" />}
              {toast.type === 'error' && <AlertCircle size={16} className="text-rose-500 shrink-0" />}
              {toast.type === 'info' && <Info size={16} className="text-[var(--accent)] shrink-0" />}
              <span className="truncate text-[var(--text-primary)]">{toast.message}</span>
            </div>

            <button
              onClick={() => removeToast(toast.id)}
              className="text-[var(--text-muted)] hover:text-[var(--text-primary)] transition-colors p-0.5 shrink-0 cursor-pointer"
            >
              <X size={13} />
            </button>
          </div>
        ))}
      </div>
    </ToastContext.Provider>
  );
};

// eslint-disable-next-line react-refresh/only-export-components
export const useToast = (): { addToast: (opts: { message: string; type?: 'success' | 'error' | 'info' }) => void } => {
  const ctx = useContext(ToastContext);
  if (!ctx) {
    throw new Error('useToast must be used within a ToastProvider');
  }
  return ctx;
};
