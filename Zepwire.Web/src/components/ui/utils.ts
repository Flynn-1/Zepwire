/**
 * Utility function to conditionally combine class names.
 * Safe for React 19 and Tailwind CSS v4 without external dependencies.
 */
export function cn(...classes: (string | undefined | null | false)[]): string {
  return classes.filter(Boolean).join(' ');
}
