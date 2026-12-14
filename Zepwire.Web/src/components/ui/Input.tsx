import React, { forwardRef, useId } from 'react';
import { LucideIcon, X } from 'lucide-react';
import { cn } from './utils';

export interface InputProps extends React.InputHTMLAttributes<HTMLInputElement> {
  label?: string;
  error?: string;
  helperText?: string;
  leftIcon?: LucideIcon;
  rightIcon?: LucideIcon;
  onClear?: () => void;
  containerClassName?: string;
  labelClassName?: string;
  errorClassName?: string;
  helperClassName?: string;
}

export const Input = forwardRef<HTMLInputElement, InputProps>(
  (
    {
      id: customId,
      label,
      error,
      helperText,
      leftIcon: LeftIcon,
      rightIcon: RightIcon,
      onClear,
      containerClassName,
      labelClassName,
      errorClassName,
      helperClassName,
      className,
      disabled,
      value,
      ...props
    },
    ref
  ) => {
    const generatedId = useId();
    const id = customId || generatedId;
    const hasValue = value !== undefined && value !== null && String(value).length > 0;

    return (
      <div className={cn('w-full flex flex-col', containerClassName)}>
        {label && (
          <label
            htmlFor={id}
            className={cn(
              'block text-xs font-semibold text-[var(--text-primary)] mb-1.5 select-none',
              labelClassName
            )}
          >
            {label}
          </label>
        )}

        <div className="relative flex items-center w-full">
          {LeftIcon && (
            <div className="absolute left-3 flex items-center pointer-events-none text-[var(--text-muted)]">
              <LeftIcon size={14} className="shrink-0" />
            </div>
          )}

          <input
            ref={ref}
            id={id}
            disabled={disabled}
            value={value}
            autoComplete={props.autoComplete ?? (props.type === 'password' ? 'new-password' : 'off')}
            data-lpignore="true"
            data-1p-ignore="true"
            data-form-type="other"
            aria-invalid={Boolean(error)}
            aria-describedby={
              error ? `${id}-error` : helperText ? `${id}-helper` : undefined
            }
            className={cn(
              'w-full h-9 rounded-[var(--radius-control)] text-xs bg-[var(--input-bg)] text-[var(--text-primary)]',
              'border border-[var(--border)] transition-colors placeholder:text-[var(--text-muted)]',
              'focus:outline-none focus:border-[var(--input-focus-border)] focus:ring-2 focus:ring-[var(--input-focus-ring)]',
              'disabled:opacity-50 disabled:cursor-not-allowed',
              LeftIcon ? 'pl-9' : 'pl-3',
              RightIcon || onClear ? 'pr-9' : 'pr-3',
              error &&
                'border-rose-500 focus:border-rose-500 focus:ring-rose-500/20 text-rose-600 dark:text-rose-400',
              className
            )}
            {...props}
          />

          {onClear && hasValue && !disabled && (
            <button
              type="button"
              onClick={onClear}
              className="absolute right-2.5 p-1 rounded-md text-[var(--text-muted)] hover:text-[var(--text-primary)] hover:bg-[var(--bg-hover)] cursor-pointer transition-colors"
              title="Clear input"
            >
              <X size={12} />
            </button>
          )}

          {!onClear && RightIcon && (
            <div className="absolute right-3 flex items-center pointer-events-none text-[var(--text-muted)]">
              <RightIcon size={14} className="shrink-0" />
            </div>
          )}
        </div>

        {error ? (
          <p
            id={`${id}-error`}
            className={cn('text-[11px] text-rose-500 font-medium mt-1', errorClassName)}
          >
            {error}
          </p>
        ) : helperText ? (
          <p
            id={`${id}-helper`}
            className={cn('text-[11px] text-[var(--text-muted)] mt-1', helperClassName)}
          >
            {helperText}
          </p>
        ) : null}
      </div>
    );
  }
);

Input.displayName = 'Input';
