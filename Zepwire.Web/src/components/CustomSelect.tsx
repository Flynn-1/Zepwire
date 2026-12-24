/* Legacy lint rules disabled for legacy code (pragmatic scoping) */
/* eslint-disable react-hooks/purity */
/* eslint-disable react-hooks/refs */

import React, { useState, useRef, useEffect, useLayoutEffect, useMemo, useCallback } from 'react';
import { createPortal } from 'react-dom';
import { ChevronDown, Check, Search } from 'lucide-react';

export interface CustomSelectOption {
  value: string;
  label: string;
  icon?: React.ReactNode;
}

export interface CustomSelectProps {
  value: string;
  options: CustomSelectOption[];
  onChange: (value: string) => void;
  label?: string;
  placeholder?: string;
  className?: string;
  buttonClassName?: string;
  menuClassName?: string;
  disabled?: boolean;
  searchable?: boolean;
  /**
   * Theme variant. CustomSelect dynamically inherits runtime theme variables (--bg-surface, --border, etc.)
   * across all 24 themes. This prop is maintained for backward compatibility.
   */
  theme?: 'light' | 'dark';
}

export default function CustomSelect({
  value,
  options,
  onChange,
  label,
  placeholder = 'Select...',
  className = '',
  buttonClassName = '',
  menuClassName = '',
  disabled = false,
  searchable
}: CustomSelectProps) {
  const [isOpen, setIsOpen] = useState(false);
  const [searchTerm, setSearchTerm] = useState('');
  const buttonRef = useRef<HTMLButtonElement>(null);
  const searchInputRef = useRef<HTMLInputElement>(null);
  const portalIdRef = useRef(`select-portal-${Math.random().toString(36).substring(2, 9)}`);

  const [menuCoords, setMenuCoords] = useState<{
    top?: number;
    bottom?: number;
    left: number;
    width: number;
    maxHeight: number;
    isFlipped: boolean;
  } | null>(null);

  const shouldShowSearch = useMemo(() => {
    if (typeof searchable === 'boolean') return searchable;
    return options.length >= 5;
  }, [searchable, options.length]);

  const updateCoords = useCallback(() => {
    if (buttonRef.current) {
      const rect = buttonRef.current.getBoundingClientRect();
      const spaceBelow = window.innerHeight - rect.bottom;
      const spaceAbove = rect.top;
      const estimatedMenuHeight = Math.min(
        options.length * 36 + (shouldShowSearch ? 46 : 0) + 12,
        288
      );

      // Position above if space below is limited AND space above is greater
      const isFlipped = spaceBelow < estimatedMenuHeight && spaceAbove > spaceBelow;
      const width = rect.width > 0 ? rect.width : 200;

      // Keep within horizontal viewport boundaries
      let left = rect.left;
      if (left + width > window.innerWidth - 8) {
        left = Math.max(8, window.innerWidth - width - 8);
      }

      if (isFlipped) {
        setMenuCoords({
          bottom: window.innerHeight - rect.top + 4,
          left,
          width,
          maxHeight: Math.max(100, Math.min(spaceAbove - 12, 288)),
          isFlipped: true
        });
      } else {
        setMenuCoords({
          top: rect.bottom + 4,
          left,
          width,
          maxHeight: Math.max(100, Math.min(spaceBelow - 12, 288)),
          isFlipped: false
        });
      }
    }
  }, [options.length, shouldShowSearch]);

  useLayoutEffect(() => {
    if (isOpen) {
      setSearchTerm('');
      updateCoords();
      const handleScrollOrResize = () => updateCoords();
      window.addEventListener('scroll', handleScrollOrResize, true);
      window.addEventListener('resize', handleScrollOrResize);

      // Auto focus search input when opened
      const timer = setTimeout(() => {
        if (searchInputRef.current) {
          searchInputRef.current.focus();
        }
      }, 50);

      return () => {
        clearTimeout(timer);
        window.removeEventListener('scroll', handleScrollOrResize, true);
        window.removeEventListener('resize', handleScrollOrResize);
      };
    } else {
      setMenuCoords(null);
    }
  }, [isOpen, updateCoords]);

  useEffect(() => {
    function handleClickOutside(e: MouseEvent) {
      if (
        buttonRef.current &&
        !buttonRef.current.contains(e.target as Node)
      ) {
        const portalEl = document.getElementById(portalIdRef.current);
        if (portalEl && portalEl.contains(e.target as Node)) {
          return;
        }
        setIsOpen(false);
      }
    }
    document.addEventListener('mousedown', handleClickOutside);
    return () => document.removeEventListener('mousedown', handleClickOutside);
  }, []);

  // Close on Escape key press
  useEffect(() => {
    if (!isOpen) return;

    const handleKeyDown = (e: KeyboardEvent) => {
      if (e.key === 'Escape') {
        e.preventDefault();
        setIsOpen(false);
      }
    };

    window.addEventListener('keydown', handleKeyDown);
    return () => window.removeEventListener('keydown', handleKeyDown);
  }, [isOpen]);

  const selectedOption = useMemo(() => {
    const valLower = (value || '').trim().toLowerCase();
    const found = options.find(o => o.value.trim().toLowerCase() === valLower);
    if (found) return found;
    if (value) return { value, label: value };
    return { value: '', label: placeholder };
  }, [options, value, placeholder]);

  const filteredOptions = useMemo(() => {
    if (!searchTerm.trim()) return options;
    const term = searchTerm.toLowerCase().trim();
    return options.filter(o => 
      o.label.toLowerCase().includes(term) || 
      o.value.toLowerCase().includes(term)
    );
  }, [options, searchTerm]);

  const hasExplicitWidth = /(^|\s)(w-|min-w-|max-w-)/.test(className);
  return (
    <div className={`relative ${hasExplicitWidth ? '' : 'w-full'} ${className}`}>
      {label && (
        <label className="block text-[11px] font-medium text-[var(--text-muted)] mb-1.5">
          {label}
        </label>
      )}
      <button
        ref={buttonRef}
        type="button"
        disabled={disabled}
        aria-expanded={isOpen}
        aria-haspopup="listbox"
        onClick={() => {
          if (!isOpen) {
            updateCoords();
          }
          setIsOpen(!isOpen);
        }}
        className={`squircle w-full flex items-center justify-between rounded-[10px] h-9 px-3 transition-[background-color,border-color,transform] duration-100 active:scale-[0.99] shadow-none text-xs font-sans cursor-pointer disabled:opacity-50 disabled:cursor-not-allowed border border-[var(--border)] bg-[var(--input-bg)] hover:bg-[var(--bg-hover)] text-[var(--text-primary)] focus:border-[var(--input-focus-border)] focus:ring-2 focus:ring-[var(--input-focus-ring)] outline-none ${buttonClassName}`}
      >
        <span className="truncate flex items-center gap-2">
          {selectedOption?.icon}
          <span className="truncate">{selectedOption?.label || placeholder}</span>
        </span>
        <ChevronDown
          size={14}
          className={`text-[var(--text-muted)] shrink-0 ml-2 transition-transform duration-150 ease-[var(--ease-out)] ${
            isOpen ? 'rotate-180' : ''
          }`}
        />
      </button>

      {isOpen && menuCoords &&
        createPortal(
          <div
            id={portalIdRef.current!}
            role="listbox"
            style={{
              position: 'fixed',
              ...(menuCoords.top !== undefined ? { top: `${menuCoords.top}px` } : {}),
              ...(menuCoords.bottom !== undefined ? { bottom: `${menuCoords.bottom}px` } : {}),
              left: `${menuCoords.left}px`,
              width: `${menuCoords.width}px`,
              maxHeight: `${menuCoords.maxHeight}px`,
              zIndex: 99999
            }}
            className={`rounded-xl shadow-xl text-xs overflow-hidden flex flex-col bg-[var(--bg-surface)] border border-[var(--border)] text-[var(--text-primary)] ${
              menuCoords.isFlipped ? 'popover-origin-bottom' : 'popover-origin-top'
            } ${menuClassName}`}
          >
            {/* Search Bar inside Dropdown Menu */}
            {shouldShowSearch && (
              <div className="p-2 border-b shrink-0 border-[var(--border)] bg-[var(--input-bg)]">
                <div className="relative flex items-center">
                  <Search size={13} className="absolute left-2.5 shrink-0 text-[var(--text-muted)]" />
                  <input
                    ref={searchInputRef}
                    type="text"
                    placeholder="Search options..."
                    value={searchTerm}
                    onChange={e => setSearchTerm(e.target.value)}
                    onClick={e => e.stopPropagation()}
                    className="w-full border border-[var(--border)] rounded-md py-1 pl-8 pr-2 text-xs outline-none transition-colors bg-[var(--bg-surface)] text-[var(--text-primary)] placeholder:text-[var(--text-muted)] focus:border-[var(--input-focus-border)] focus:ring-1 focus:ring-[var(--input-focus-ring)]"
                  />
                </div>
              </div>
            )}

            {/* Options List */}
            <div className="overflow-y-auto py-1 custom-scrollbar flex-1">
              {filteredOptions.length === 0 ? (
                <div className="px-3.5 py-3 text-[11px] italic text-center text-[var(--text-muted)]">
                  No matching options
                </div>
              ) : (
                filteredOptions.map(option => {
                  const isSelected = option.value === value;
                  return (
                    <button
                      key={option.value}
                      type="button"
                      onClick={() => {
                        onChange(option.value);
                        setIsOpen(false);
                      }}
                      className={`w-full text-left px-3.5 py-2 flex items-center justify-between gap-3 transition-colors cursor-pointer ${
                        isSelected
                          ? 'bg-[var(--sidebar-active-bg)] text-[var(--sidebar-active-txt)] font-semibold'
                          : 'hover:bg-[var(--bg-hover)] text-[var(--text-primary)]'
                      }`}
                    >
                      <span className="flex items-center gap-2 truncate">
                        {option.icon}
                        <span className="truncate">{option.label}</span>
                      </span>
                      {isSelected && (
                        <Check size={14} className="text-[var(--sidebar-active-ind)] shrink-0" />
                      )}
                    </button>
                  );
                })
              )}
            </div>
          </div>,
          document.body
        )}
    </div>
  );
}
