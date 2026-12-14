import React, { useEffect, useRef } from 'react';
import { createPortal } from 'react-dom';
import { LucideIcon, X } from 'lucide-react';
import { cn } from './utils';

export type DrawerSize = 'sm' | 'md' | 'lg' | 'xl' | '2xl' | 'full';
export type DrawerSide = 'right' | 'left';

export interface DrawerProps {
  isOpen: boolean;
  onClose: () => void;
  title: string;
  subtitle?: string;
  icon?: LucideIcon;
  children: React.ReactNode;
  footer?: React.ReactNode;
  size?: DrawerSize;
  side?: DrawerSide;
  closeOnBackdropClick?: boolean;
  closeOnEsc?: boolean;
  showCloseButton?: boolean;
  className?: string;
  bodyClassName?: string;
  headerClassName?: string;
  footerClassName?: string;
}

const sizeStyles: Record<DrawerSize, string> = {
  sm: 'max-w-sm',
  md: 'max-w-md',
  lg: 'max-w-lg',
  xl: 'max-w-xl',
  '2xl': 'max-w-2xl',
  full: 'max-w-full',
};

export function Drawer({
  isOpen,
  onClose,
  title,
  subtitle,
  icon: Icon,
  children,
  footer,
  size = 'lg',
  side = 'right',
  closeOnBackdropClick = true,
  closeOnEsc = true,
  showCloseButton = true,
  className,
  bodyClassName,
  headerClassName,
  footerClassName,
}: DrawerProps) {
  const drawerRef = useRef<HTMLDivElement>(null);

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

  // Lock body scroll when drawer is open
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
      className="fixed inset-0 z-50 flex overflow-hidden bg-black/50 backdrop-blur-xs animate-in fade-in duration-200"
      onClick={closeOnBackdropClick ? onClose : undefined}
      role="presentation"
    >
      <div
        ref={drawerRef}
        role="dialog"
        aria-modal="true"
        aria-labelledby="drawer-title"
        className={cn(
          'fixed inset-y-0 z-50 w-full bg-[var(--bg-surface)] shadow-2xl flex flex-col overflow-hidden',
          'animate-in duration-200 ease-out',
          side === 'right' && 'right-0 md:rounded-l-[20px] border-l border-[var(--border)] slide-in-from-right',
          side === 'left' && 'left-0 md:rounded-r-[20px] border-r border-[var(--border)] slide-in-from-left',
          sizeStyles[size],
          className
        )}
        onClick={(e) => e.stopPropagation()}
      >
        {/* Header */}
        <div
          className={cn(
            'px-5 py-4 border-b border-[var(--border)] bg-[var(--bg-app)] flex items-center justify-between shrink-0',
            headerClassName
          )}
        >
          <div className="flex items-center gap-3 min-w-0 pr-2">
            {Icon && (
              <div className="w-7 h-7 rounded-[10px] bg-[var(--accent)] text-[var(--accent-fg)] flex items-center justify-center shrink-0">
                <Icon size={14} />
              </div>
            )}
            <div className="min-w-0">
              <h2
                id="drawer-title"
                className="text-sm font-semibold text-[var(--text-primary)] truncate"
              >
                {title}
              </h2>
              {subtitle && (
                <p className="text-[11px] text-[var(--text-muted)] mt-0.5 truncate">
                  {subtitle}
                </p>
              )}
            </div>
          </div>

          {showCloseButton && (
            <button
              type="button"
              onClick={onClose}
              className="squircle inline-flex items-center justify-center min-w-[28px] min-h-[28px] p-1 rounded-[10px] text-[var(--text-muted)] hover:text-[var(--text-primary)] hover:bg-[var(--bg-hover)] active:scale-[0.95] cursor-pointer transition-[color,background-color,transform] duration-100 shrink-0 focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-[var(--ring)]"
              aria-label="Close drawer"
            >
              <X size={16} />
            </button>
          )}
        </div>

        {/* Body */}
        <div className={cn('p-5 overflow-y-auto overscroll-contain flex-1 text-xs text-[var(--text-primary)] space-y-5', bodyClassName)}>
          {children}
        </div>

        {/* Footer */}
        {footer && (
          <div
            className={cn(
              'px-5 py-3.5 border-t border-[var(--border)] bg-[var(--bg-app)] flex items-center justify-end gap-2.5 shrink-0',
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
