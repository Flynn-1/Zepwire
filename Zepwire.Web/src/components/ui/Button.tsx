import React, { forwardRef } from 'react';
import { LucideIcon, Loader2 } from 'lucide-react';
import { cn } from './utils';

export type ButtonVariant = 'primary' | 'secondary' | 'outline' | 'ghost' | 'danger';
export type ButtonSize = 'sm' | 'md' | 'lg';

export interface ButtonProps extends React.ButtonHTMLAttributes<HTMLButtonElement> {
  variant?: ButtonVariant;
  size?: ButtonSize;
  icon?: LucideIcon;
  iconPosition?: 'left' | 'right';
  iconClassName?: string;
  loading?: boolean;
  loadingText?: string;
  fullWidth?: boolean;
  children?: React.ReactNode;
}

const variantStyles: Record<ButtonVariant, string> = {
  primary:
    'bg-[var(--accent)] text-[var(--accent-fg)] hover:opacity-90 active:opacity-100 shadow-[inset_0_1px_0_rgba(255,255,255,0.14)] border border-transparent',
  secondary:
    'bg-[var(--input-bg)] text-[var(--text-primary)] border border-[var(--border)] hover:bg-[var(--bg-hover)] active:bg-[var(--bg-active)] shadow-xs',
  outline:
    'bg-transparent text-[var(--text-primary)] border border-[var(--border)] hover:bg-[var(--bg-hover)] active:bg-[var(--bg-active)]',
  ghost:
    'bg-transparent text-[var(--text-muted)] hover:text-[var(--text-primary)] hover:bg-[var(--bg-hover)] active:bg-[var(--bg-active)] border border-transparent',
  danger:
    'bg-rose-600 text-white hover:bg-rose-700 active:bg-rose-800 shadow-xs border border-transparent focus-visible:ring-rose-500',
};

const sizeStyles: Record<ButtonSize, string> = {
  sm: 'h-8 px-2.5 text-xs gap-1.5',
  md: 'h-9 px-3.5 text-xs font-semibold gap-2',
  lg: 'h-10 px-4 text-sm font-semibold gap-2.5',
};

const iconSizes: Record<ButtonSize, number> = {
  sm: 13,
  md: 15,
  lg: 17,
};

export const Button = forwardRef<HTMLButtonElement, ButtonProps>(
  (
    {
      variant = 'primary',
      size = 'md',
      icon: Icon,
      iconPosition = 'left',
      iconClassName,
      loading = false,
      loadingText,
      fullWidth = false,
      disabled,
      className,
      children,
      type = 'button',
      ...props
    },
    ref
  ) => {
    const isActuallyDisabled = disabled || loading;
    const iconSize = iconSizes[size];

    return (
      <button
        ref={ref}
        type={type}
        disabled={isActuallyDisabled}
        aria-busy={loading}
        className={cn(
          'squircle inline-flex items-center justify-center font-medium rounded-[10px] transition-[background-color,border-color,color,opacity,transform] duration-150 ease-[var(--ease-out)] cursor-pointer select-none active:scale-[0.98]',
          'disabled:cursor-not-allowed disabled:opacity-50 disabled:active:scale-100',
          'focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-[var(--ring)] focus-visible:ring-offset-2 focus-visible:ring-offset-[var(--bg-surface)]',
          variantStyles[variant],
          sizeStyles[size],
          fullWidth && 'w-full',
          className
        )}
        {...props}
      >
        {loading ? (
          <>
            <Loader2 size={iconSize} className="animate-spin shrink-0" />
            <span>{loadingText || children}</span>
          </>
        ) : (
          <>
            {Icon && iconPosition === 'left' && (
              <Icon size={iconSize} className={cn('shrink-0', iconClassName)} />
            )}
            {children && <span>{children}</span>}
            {Icon && iconPosition === 'right' && (
              <Icon size={iconSize} className={cn('shrink-0', iconClassName)} />
            )}
          </>
        )}
      </button>
    );
  }
);

Button.displayName = 'Button';
