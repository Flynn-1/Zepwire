import React, { useEffect, useRef } from 'react';
import { createPortal } from 'react-dom';
import { LucideIcon, X } from 'lucide-react';
import { cn } from './utils';

export type ModalMaxWidth = 'sm' | 'md' | 'lg' | 'xl' | '2xl' | '3xl' | '4xl';

export interface ModalProps {
  isOpen: boolean;
  onClose: () => void;
  title: string;
  description?: string;
  icon?: LucideIcon;
  children: React.ReactNode;
  footer?: React.ReactNode;
  maxWidth?: ModalMaxWidth;
  closeOnBackdropClick?: boolean;
  closeOnEsc?: boolean;
  showCloseButton?: boolean;
  className?: string;
  bodyClassName?: string;
  headerClassName?: string;
  footerClassName?: string;
}

const maxWidthStyles: Record<ModalMaxWidth, string> = {
  sm: 'max-w-sm',
  md: 'max-w-md',
  lg: 'max-w-lg',
  xl: 'max-w-xl',
  '2xl': 'max-w-2xl',
  '3xl': 'max-w-3xl',
  '4xl': 'max-w-4xl',
};

export function Modal({
  isOpen,
  onClose,
  title,
  description,
  icon: Icon,
  children,
  footer,
  maxWidth = 'lg',
  closeOnBackdropClick = true,
  closeOnEsc = true,
  showCloseButton = true,
  className,
  bodyClassName,
  headerClassName,
  footerClassName,
}: ModalProps) {
  const modalRef = useRef<HTMLDivElement>(null);

  // Close on Escape key press
  useEffect(() => {
    if (!isOpen || !closeOnEsc) return;

    const handleKeyDown = (e: KeyboardEvent) => {
      if (e.key === 'Escape') {
        e.preventDefault();
        onClose();
      }
    };

    window.addEventListener('keydown', handleKeyDown);
    return () => window.removeEventListener('keydown', handleKeyDown);
  }, [isOpen, closeOnEsc, onClose]);

  // Lock body scroll when modal is open
  useEffect(() => {
    if (!isOpen) return;

    const previousOverflow = document.body.style.overflow;
    document.body.style.overflow = 'hidden';

    return () => {
      document.body.style.overflow = previousOverflow;
    };
  }, [isOpen]);

  if (!isOpen || typeof document === 'undefined') return null;

  return createPortal(
    <div
      className="fixed inset-0 z-50 flex items-center justify-center p-4 bg-black/60 backdrop-blur-[2px] animate-in fade-in duration-150"
      onClick={closeOnBackdropClick ? onClose : undefined}
      role="presentation"
    >
      <div
        ref={modalRef}
        role="dialog"
        aria-modal="true"
        aria-labelledby="modal-title"
        className={cn(
          'relative w-full rounded-[var(--radius-sheet)] bg-[var(--bg-surface)] border border-[var(--border)] shadow-2xl flex flex-col overflow-hidden max-h-[90dvh]',
          'animate-in zoom-in-95 duration-150',
          maxWidthStyles[maxWidth],
          className
        )}
        onClick={(e) => e.stopPropagation()}
      >
        {/* Header */}
        <div
          className={cn(
            'flex items-center justify-between px-6 py-4 border-b border-[var(--border)] bg-[var(--bg-app)] shrink-0',
            headerClassName
          )}
        >
          <div className="flex items-center gap-3 min-w-0 pr-2">
            {Icon && (
              <div className="w-8 h-8 rounded-[10px] bg-[var(--accent)] text-[var(--accent-fg)] flex items-center justify-center shrink-0">
                <Icon size={16} />
              </div>
            )}
            <div className="min-w-0">
              <h2
                id="modal-title"
                className="font-sans text-sm font-semibold text-[var(--text-primary)] truncate"
              >
                {title}
              </h2>
              {description && (
                <p className="font-sans text-xs text-[var(--text-muted)] mt-0.5 truncate">
                  {description}
                </p>
              )}
            </div>
          </div>

          {showCloseButton && (
            <button
              type="button"
              onClick={onClose}
              className="squircle inline-flex items-center justify-center min-w-[28px] min-h-[28px] p-1.5 rounded-[10px] text-[var(--text-muted)] hover:text-[var(--text-primary)] hover:bg-[var(--bg-hover)] active:scale-[0.95] transition-[color,background-color,transform] duration-100 cursor-pointer shrink-0 focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-[var(--ring)]"
              aria-label="Close dialog"
            >
              <X size={18} />
            </button>
          )}
        </div>

        {/* Body */}
        <div className={cn('p-6 overflow-y-auto overscroll-contain flex-1 text-xs text-[var(--text-primary)]', bodyClassName)}>
          {children}
        </div>

        {/* Footer */}
        {footer && (
          <div
            className={cn(
              'flex items-center justify-end gap-3 px-6 py-4 border-t border-[var(--border)] bg-[var(--bg-app)] shrink-0',
              footerClassName
            )}
          >
            {footer}
          </div>
        )}
      </div>
    </div>,
    document.body
  );
}
