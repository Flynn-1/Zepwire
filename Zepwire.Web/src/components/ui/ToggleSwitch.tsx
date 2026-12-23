export interface ToggleSwitchProps {
  isOn: boolean;
  onToggle: () => void;
  disabled?: boolean;
  ariaLabel?: string;
}

export function ToggleSwitch({ isOn, onToggle, disabled = false, ariaLabel }: ToggleSwitchProps) {
  return (
    <button
      onClick={onToggle}
      disabled={disabled}
      type="button"
      role="switch"
      aria-checked={isOn}
      aria-label={ariaLabel}
      className={`relative inline-flex h-4.5 w-8 shrink-0 items-center rounded-full transition-colors duration-200 ease-in-out cursor-pointer ${
        disabled ? 'opacity-40 cursor-not-allowed' : ''
      } ${
        isOn
          ? 'bg-[var(--accent)]'
          : 'bg-[var(--input-bg)] border border-[var(--border)]'
      }`}
    >
      <span
        className={`pointer-events-none inline-block h-3.5 w-3.5 transform rounded-full shadow-xs transition duration-200 ease-in-out ${
          isOn
            ? 'translate-x-3.5 bg-[var(--accent-fg)]'
            : 'translate-x-0.5 bg-[var(--text-muted)]'
        }`}
      />
    </button>
  );
}
