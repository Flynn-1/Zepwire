# Project: Zepwire.Web Enterprise SaaS/MSP Design System Synchronization

> **Status note (2026-12-11):** Milestones M1–M3 are DONE; M4 verification is complete (frontend build, Vitest, ESLint, and `tsc` all pass in CI). This document is the design-system specification record; the stack references below (React 19.2, Vite, Tailwind v4) remain current.

## Architecture
- **Framework & Build**: React 19.2.0, Vite, TypeScript, Tailwind CSS v4.3.1 (`@tailwindcss/vite`), Lucide React.
- **Theme Engine**: `src/lib/theme.ts` manages 24 runtime theme presets, setting CSS custom properties (`--bg-app`, `--bg-surface`, `--bg-card`, `--border`, `--text-primary`, `--text-muted`, `--accent`, `--accent-fg`, `--input-bg`, `--ring`, etc.) on `:root`, toggling `.dark`/`.light` classes, and persisting to `localStorage.getItem('at_theme')`.
- **Token Architecture**:
  - Semantic theme tokens configured in `src/index.css` via `@theme` mapping directly to runtime CSS variables: `--color-app: var(--bg-app); --color-surface: var(--bg-surface); --color-card: var(--bg-card); --color-border: var(--border); --color-text-primary: var(--text-primary); --color-text-muted: var(--text-muted); --color-accent: var(--accent); --color-accent-fg: var(--accent-fg); --color-input: var(--input-bg); --color-hover: var(--bg-hover); --color-active: var(--bg-active); --color-ring: var(--ring);`.
  - Elimination of brute-force `!important` utility overrides that invert dark slate badges/headers in light mode.
- **Shared UI Library**:
  - Atomic primitives in `src/components/ui/` (`Button.tsx`, `Badge.tsx`, `Input.tsx`, `Modal.tsx`, `Drawer.tsx`, `Card.tsx`).
  - Standardized border radiuses: `rounded-lg` for interactive controls and inputs, `rounded-xl` for cards, modals, and container panels.
  - Standardized sizing and padding scales.
- **Anti-AI Slop Standards**:
  - Zero neon focus glows (`.glow-input-*`), zero synthetic glassmorphism (`.glass-card`), zero raw box-shadow glows.
  - Crisp enterprise typography (Inter, JetBrains Mono), balanced paddings, and high contrast adhering to WCAG AA across both dark and light modes.
- **Functional Preservation**:
  - 100% preservation of all interactive controls, SignalR socket lifecycles, DOM contracts, test IDs, and state handlers.

## Feature Inventory
| # | Feature | Description | Milestone | Source |
|---|---------|-------------|-----------|--------|
| 1 | Tailwind v4 Semantic Token Mapping | Map `@theme` color tokens in `index.css` to runtime CSS custom properties | M1 | R1, survey |
| 2 | Brute-force `!important` Cleanup | Remove conflicting `!important` utility overrides in `index.css:328-425` | M1 | R1, R2, survey |
| 3 | AI Slop Style Eradication | Remove `.glass-card`, `.glow-input-cyan`, `.glow-input-purple`, and radial gradients | M1 | R2, survey |
| 4 | Dead Code Removal | Remove unused legacy `src/App.css` | M1 | R1, survey |
| 5 | Shared Button Primitive | Create `src/components/ui/Button.tsx` (primary, secondary, outline, ghost, danger) | M1 | R1, survey |
| 6 | Shared Badge Primitive | Create `src/components/ui/Badge.tsx` (success, warning, danger, info, neutral, accent) | M1 | R1, survey |
| 7 | Shared Input Primitive | Create `src/components/ui/Input.tsx` with standardized height, borders, and focus ring | M1 | R1, survey |
| 8 | Shared Modal Container | Create `src/components/ui/Modal.tsx` replacing inconsistent ad-hoc modal backdrops | M1 | R1, survey |
| 9 | Shared Drawer Primitive | Create `src/components/ui/Drawer.tsx` for member and hardware side inspectors | M1 | R1, survey |
| 10 | Shared Card Primitive | Create `src/components/ui/Card.tsx` for metric tiles and view panels | M1 | R1, survey |
| 11 | CustomSelect Harmonization | Refactor `src/components/CustomSelect.tsx` to read dynamic theme variables instead of hardcoded hex codes | M1 | R1, R2, survey |
| 12 | App Shell & Navigation Unification | Synchronize `App.tsx`, `Sidebar.tsx`, `Topbar.tsx`, and notice dialog with shared design tokens | M1 | R1, survey |
| 13 | DashboardView Synchronization | Harmonize `DashboardView.tsx` metrics tiles, donut gauge, and fleet table with shared tokens | M2 | R1, R2, survey |
| 14 | HardwareDetailsView Modernization | Harmonize `HardwareDetailsView.tsx` specs grid, diagnostic panels, and patch audit table | M2 | R1, survey |
| 15 | Terminal Container Harmonization | Eliminate neon glows in `HardwareDetailsView.tsx` terminal switches and contextualize terminal container for both light/dark modes | M2 | R1, R2, survey |
| 16 | UserManagementView Synchronization | Harmonize team directory table, drawer, Add User modal, and RBAC permission matrix | M3 | R1, survey |
| 17 | 2FA Reset Dialog & Button Polish | Standardize 2FA reset dialog and replace unstyled `text-black bg-amber-400` button with semantic tokens | M3 | R1, R2, survey |
| 18 | ServerConfigView Modernization | Eliminate raw inline styles and raw sky tokens in `ServerConfigView.tsx` | M3 | R1, R2, survey |
| 19 | ServerConfig Modals & Admins List | Harmonize Admin Invite OTP modal, Revoke dialog, and SMTP test status with shared tokens | M3 | R1, survey |
| 20 | OrganizationView Synchronization | Harmonize `OrganizationView.tsx`, `BrandingView.tsx`, `ApiKeysView.tsx`, and MSP modals | M3 | R1, survey |
| 21 | Dual-Theme Contrast Verification | Verify contrast ratios, theme toggles, and zero unstyled elements across dark/light modes | M4 | R2, survey |
| 22 | Functional & Interactive Verification | Verify all interactive controls, SignalR lifecycles, and test suites pass with 0 regressions | M4 | R3, survey |

## Milestones
| # | Name | Scope | Dependencies | Status |
|---|------|-------|-------------|--------|
| M1 | Design Tokens, Global Styles & Shared UI Primitives | `index.css`, `App.css`, `CustomSelect.tsx`, `src/components/ui/` (`Button`, `Badge`, `Input`, `Modal`, `Drawer`, `Card`), `App.tsx` shell | none | DONE |
| M2 | Dashboard & Telemetry/Hardware Views Synchronization | `DashboardView.tsx`, `HardwareDetailsView.tsx`, terminal controls, patch tables, metric widgets | M1 | DONE |
| M3 | Administration, Server Config & Organization Views Synchronization | `UserManagementView.tsx`, `ServerConfigView.tsx`, `OrganizationView.tsx`, `BrandingView.tsx`, `ApiKeysView.tsx` | M1, M2 | DONE |
| M4 | Comprehensive Verification, Dual-Theme Audit & Adversarial Hardening | Full build (`vite build`), test suite (`npm test`), dark/light contrast audit, forensic integrity audit | M1, M2, M3 | IN_PROGRESS |

## Interface Contracts
### Design Tokens ↔ Components
- Tailwind classes mapped in `@theme`:
  - Backgrounds: `bg-app`, `bg-surface`, `bg-card`, `bg-hover`, `bg-active`, `bg-input`
  - Borders: `border-border`
  - Typography: `text-text-primary`, `text-text-muted`, `text-accent`, `text-accent-fg`
  - Radii: `rounded-lg` (controls/inputs), `rounded-xl` (cards/modals)

### Shared UI Primitives (`src/components/ui/`)
- `Button`: `variant: 'primary' | 'secondary' | 'outline' | 'ghost' | 'danger'`, `size: 'sm' | 'md' | 'lg'`, `icon?: LucideIcon`, standard HTML button props.
- `Badge`: `variant: 'success' | 'warning' | 'danger' | 'info' | 'neutral' | 'accent'`, `dot?: boolean`, standard span props.
- `Input`: Standard input props with consistent height `h-9`, padding, focus ring using theme variables.
- `Modal`: `isOpen: boolean`, `onClose: () => void`, `title: string`, `icon?: LucideIcon`, `children: ReactNode`, `footer?: ReactNode`, `maxWidth?: 'sm' | 'md' | 'lg' | 'xl' | '2xl'`.
- `Drawer`: `isOpen: boolean`, `onClose: () => void`, `title: string`, `children: ReactNode`.
- `Card`: `title?: string`, `subtitle?: string`, `actions?: ReactNode`, `children: ReactNode`, `className?: string`.

## Code Layout & Write Boundaries
- **Milestone 1**:
  - `Zepwire.Web/src/index.css`
  - `Zepwire.Web/src/App.css` (deletion or cleanup)
  - `Zepwire.Web/src/components/CustomSelect.tsx`
  - `Zepwire.Web/src/components/ui/` (all new files)
  - `Zepwire.Web/src/App.tsx`, `Zepwire.Web/src/components/Sidebar.tsx`, `Zepwire.Web/src/components/Topbar.tsx`
- **Milestone 2**:
  - `Zepwire.Web/src/components/DashboardView.tsx`
  - `Zepwire.Web/src/components/HardwareDetailsView.tsx`
- **Milestone 3**:
  - `Zepwire.Web/src/components/UserManagementView.tsx`
  - `Zepwire.Web/src/components/ServerConfigView.tsx`
  - `Zepwire.Web/src/components/OrganizationView.tsx`
  - `Zepwire.Web/src/components/BrandingView.tsx`
  - `Zepwire.Web/src/components/ApiKeysView.tsx`
- **Milestone 4**:
  - Verification across all views, test suites, and theme toggling.
