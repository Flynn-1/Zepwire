# Handoff Report: Shared UI Component Suite Specification (`Zepwire.Web/src/components/ui/`)

**Agent**: `teamwork_explorer_m1_2`  
**Milestone**: M1 (Design Tokens, Global Styles & Shared UI Primitives)  
**Target Path**: `/Users/sam/Documents/zepwire/Zepwire.Web/src/components/ui/`  
**Status**: Complete  

---

## 1. Observation

### 1.1 Existing Codebase & Environment State
- **React & Toolchain Version** (`Zepwire.Web/package.json:20-26`):
  ```json
  "dependencies": {
    "lucide-react": "^1.20.0",
    "react": "^19.2.6",
    "react-dom": "^19.2.6",
    "tailwindcss": "^4.3.1"
  }
  ```
  Neither `clsx` nor `tailwind-merge` is installed in `package.json`. A zero-dependency class concatenator utility (`cn`) is required.
- **TypeScript Compiler Constraints** (`Zepwire.Web/tsconfig.app.json:20-25`):
  ```json
  "jsx": "react-jsx",
  "erasableSyntaxOnly": true,
  "noFallthroughCasesInSwitch": true
  ```
  TypeScript is configured with `erasableSyntaxOnly: true`, prohibiting TypeScript enums in favor of string literal union types (`'primary' | 'secondary' | ...`).
- **UI Directory Absence**:
  `find_by_name` for `ui` under `Zepwire.Web/src/components` returned `Found 0 results`. `Zepwire.Web/src/components/ui/` does not currently exist and must be created in Milestone 1.
- **Runtime Theme System** (`Zepwire.Web/src/lib/theme.ts:22-50, 490-536`):
  `applyTheme()` sets CSS custom properties on `:root` across 24 themes:
  - `--bg-app`: Application canvas background
  - `--bg-surface`: Card, modal, drawer, and table container surfaces
  - `--border`: Primary border token
  - `--text-primary`: Primary text color
  - `--text-muted`: Secondary/muted text color
  - `--accent`: Active brand accent
  - `--accent-fg`: Contrast foreground on accent
  - `--accent-bg`: `color-mix(in srgb, var(--accent) 12%, transparent)`
  - `--accent-border`: `color-mix(in srgb, var(--accent) 30%, transparent)`
  - `--input-bg`: Field and neutral tag background
  - `--input-focus-border`, `--input-focus-ring`: Focus states
  - `--ring`: Active focus ring variable
  - `--bg-hover`, `--bg-active`: Universal interactive overlays
- **Existing Ad-Hoc Component Styling Inconsistencies**:
  - Modals (`BulkImportModal.tsx:262-280`, `UserManagementView.tsx:1500-1550`): Inline styles like `style={{ backgroundColor: 'rgba(0,0,0,0.6)' }}`, manual `max-w-4xl rounded-2xl` without uniform radius.
  - Drawers (`UserManagementView.tsx:1066-1077`): Ad-hoc column grids or slide-ins with varying headers, paddings, and close buttons.
  - Cards (`DashboardView.tsx:574-585`): Duplicated `rounded-xl border border-[var(--border)] bg-[var(--bg-surface)] p-5 shadow-xs` wrappers.
  - Badges (`InventoryView.tsx:1208-1215`): Hardcoded utility combinations like `bg-emerald-50 dark:bg-emerald-500/10 text-emerald-700 dark:text-emerald-400 border-emerald-200 dark:border-emerald-500/20`.
  - Inputs (`UserManagementView.tsx:871, 1311`): Disparate input heights (`py-1.5`, `py-1`), inconsistent focus rings, missing label/error associations.

---

## 2. Logic Chain

1. **Anti-AI Slop & Theme Neutrality**: Hardcoded hex codes (`#1e1e1e`, `#38bdf8`) or dark-slate-only utilities fail in light mode or across Zepwire's 24 runtime theme presets (`light`, `dark`, `mono`, `paper`, `carbon`, etc.). Therefore, all UI primitives must bind directly to CSS variables (`var(--bg-surface)`, `var(--bg-app)`, `var(--border)`, `var(--text-primary)`, `var(--text-muted)`, `var(--accent)`, `var(--accent-fg)`, `var(--ring)`, `var(--input-bg)`).
2. **Radius Standardization**: In accordance with `PROJECT.md:11` and `PROJECT.md:59`:
   - Interactive controls and inputs (`Button`, `Input`, `Badge`) standardize on `rounded-lg` (or `rounded-md`/`rounded-full` for badges).
   - Structural container panels (`Card`, `Modal`, `Drawer`) standardize on `rounded-xl`.
3. **React 19 & Lucide Compatibility**:
   - React 19 deprecates `defaultProps` and supports direct `ref` forwarding. Using `forwardRef` ensures 100% backward and forward compatibility without runtime warnings.
   - Icons accept `LucideIcon` (`React.ComponentType<{ size?: number; className?: string }>`) from `lucide-react`.
4. **WAI-ARIA & Accessibility**:
   - `Modal` and `Drawer` utilize React Portals (`createPortal` to `document.body`), bind `role="dialog"` and `aria-modal="true"`, provide ESC key dismiss listeners, lock document body scroll while mounted, and support click-outside backdrop dismissal.
   - `Button` supports `loading` with `Loader2` spinner and `aria-busy="true"`.
   - `Input` links `label`, `error`, and `helperText` via `useId()` and `aria-invalid`/`aria-describedby`.
5. **Zero External Dependency Helper**:
   - Because `clsx` and `tailwind-merge` are omitted from `package.json`, `utils.ts` exports a pure, type-safe `cn(...classes: (string | undefined | null | false)[]): string` utility.
6. **Empirical Compilation Verification**:
   - All proposed component files were validated using the local TypeScript compiler (`./node_modules/.bin/tsc --noEmit --target es2023 --module esnext --moduleResolution bundler --jsx react-jsx`).
   - The typecheck completed with exit code 0 and zero compilation errors.

---

## 3. Caveats

- **Scope Boundary**: This report provides specifications and ready-to-write proposed files for `Zepwire.Web/src/components/ui/`. It does not modify existing view files (`DashboardView.tsx`, `UserManagementView.tsx`, etc.), which will be migrated to consume these primitives during Milestones 2 and 3.
- **Portals in Test Environments**: `Modal.tsx` and `Drawer.tsx` render via `createPortal(..., document.body)`. In headless Vitest/JSDOM environments, ensure tests query via `screen.getByRole('dialog')` or `screen.getByText()`, which JSDOM natively handles against `document.body`.
- **CSS Variable Availability**: Components assume `--bg-app`, `--bg-surface`, `--border`, etc. exist on `:root`. This is guaranteed because `theme.ts` evaluates `applyTheme(getSavedThemeId())` at script evaluation time (`theme.ts:554`).

---

## 4. Conclusion

The specification and code for the shared UI component suite in `Zepwire.Web/src/components/ui/` is complete, typechecked, and ready for drop-in implementation by the Milestone 1 worker.

The suite comprises 8 files:
1. `src/components/ui/utils.ts` — Zero-dependency `cn` class combiner.
2. `src/components/ui/Button.tsx` — Button primitive (5 variants, 3 sizes, loading spinner, Lucide icon support, `rounded-lg`).
3. `src/components/ui/Badge.tsx` — Status badge primitive (6 semantic variants, status dot + pulse, pill/rounded-md support).
4. `src/components/ui/Input.tsx` — Standardized `h-9` input with icons, clear button, labels, errors, and theme focus rings.
5. `src/components/ui/Modal.tsx` — Accessible dialog container (portal, backdrop, header, body, footer, ESC/click-outside, `rounded-xl`).
6. `src/components/ui/Drawer.tsx` — Slide-over inspector panel (portal, left/right slide, backdrop, header, body, footer, ESC/click-outside).
7. `src/components/ui/Card.tsx` — Enterprise card container with composite props and composable subcomponents (`CardHeader`, `CardTitle`, `CardDescription`, `CardActions`, `CardBody`, `CardFooter`, `rounded-xl`).
8. `src/components/ui/index.ts` — Barrel export file exposing all components, subcomponents, and types.

### Implementation Reference Files Generated
The worker can copy the exact verified content from the following artifacts in this agent's folder:
- `/Users/sam/Documents/zepwire/.agents/teamwork/teamwork_explorer_m1_2/proposed_utils.ts` -> `Zepwire.Web/src/components/ui/utils.ts`
- `/Users/sam/Documents/zepwire/.agents/teamwork/teamwork_explorer_m1_2/proposed_Button.tsx` -> `Zepwire.Web/src/components/ui/Button.tsx`
- `/Users/sam/Documents/zepwire/.agents/teamwork/teamwork_explorer_m1_2/proposed_Badge.tsx` -> `Zepwire.Web/src/components/ui/Badge.tsx`
- `/Users/sam/Documents/zepwire/.agents/teamwork/teamwork_explorer_m1_2/proposed_Input.tsx` -> `Zepwire.Web/src/components/ui/Input.tsx`
- `/Users/sam/Documents/zepwire/.agents/teamwork/teamwork_explorer_m1_2/proposed_Modal.tsx` -> `Zepwire.Web/src/components/ui/Modal.tsx`
- `/Users/sam/Documents/zepwire/.agents/teamwork/teamwork_explorer_m1_2/proposed_Drawer.tsx` -> `Zepwire.Web/src/components/ui/Drawer.tsx`
- `/Users/sam/Documents/zepwire/.agents/teamwork/teamwork_explorer_m1_2/proposed_Card.tsx` -> `Zepwire.Web/src/components/ui/Card.tsx`
- `/Users/sam/Documents/zepwire/.agents/teamwork/teamwork_explorer_m1_2/proposed_index.ts` -> `Zepwire.Web/src/components/ui/index.ts`

---

## 5. Verification Method

### 5.1 Verification Commands
To independently verify the implementation after file creation:
```bash
# 1. Typecheck the entire Zepwire.Web frontend including the new ui components
cd /Users/sam/Documents/zepwire/Zepwire.Web
npx tsc --noEmit

# 2. Run existing Vitest test suites to ensure zero regressions
npm test

# 3. Build with Vite to verify packaging and asset bundling
npm run build
```

### 5.2 Verification Criteria
1. `npx tsc --noEmit` exits with code 0.
2. `npm run build` generates `/dist` without chunking or export errors.
3. Importing primitives (`import { Button, Badge, Input, Modal, Drawer, Card } from './components/ui';`) resolves with accurate TypeScript IntelliSense and zero type errors.
