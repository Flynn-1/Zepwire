# Milestone 1 Challenge Report: Empirical Stress & Edge-Case Verification

**Verdict**: **REQUEST_CHANGES**

---

## 1. Observation

### Observation 1: Missing Escape Key Handling in `CustomSelect.tsx`
- **File**: `Zepwire.Web/src/components/CustomSelect.tsx:128-143`
- **Code**:
  ```tsx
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
  ```
- **Finding**: While `Modal.tsx:56-68` and `Drawer.tsx:58-70` properly bind an `Escape` key listener (`window.addEventListener('keydown', handleKeyDown)`), `CustomSelect.tsx` only attaches a `mousedown` listener for clicks outside. When a user opens `CustomSelect` and presses the `Escape` key, the dropdown portal remains open.
- **Empirical Test Failure**: Added test in `Zepwire.Web/src/components/ui/stress.test.tsx:460-471`:
  ```bash
  npm --prefix Zepwire.Web test -- --run src/components/ui/stress.test.tsx
  ```
- **Verbatim Error**:
  ```
  FAIL  src/components/ui/stress.test.tsx > Milestone 1 Empirical Stress Test Suite > CustomSelect Dropdown Stress & Edge Cases > pressing Escape key when dropdown is open dismisses the dropdown
  Error: expect(element).not.toBeInTheDocument()

  expected document not to contain element, found <span class="truncate">EU Central (Frankfurt)</span> instead
   ❯ src/components/ui/stress.test.tsx:468:64
  ```

### Observation 2: ESLint Failures in Milestone 1 Code
- **Command**: `npm --prefix Zepwire.Web run lint`
- **Result**: Exit code 1 with 14 errors. Specifically, files modified or created in Milestone 1 introduce lint errors:
  1. `Zepwire.Web/src/components/CustomSelect.tsx:43:10`:
     ```
     43:10  error  '_theme' is assigned a value but never used  @typescript-eslint/no-unused-vars
     ```
  2. `Zepwire.Web/src/components/Topbar.tsx:60:3`:
     ```
     60:3   error  'currentTab' is defined but never used    @typescript-eslint/no-unused-vars
     ```
  3. `Zepwire.Web/src/components/ui/ui.test.tsx:11:33`:
     ```
     11:33  error  Unexpected constant truthiness on the left-hand side of a `&&` expression  no-constant-binary-expression
     ```
  4. `Zepwire.Web/src/components/Topbar.test.tsx:5:22`:
     ```
     5:22  error  'THEMES' is defined but never used  @typescript-eslint/no-unused-vars
     ```

### Observation 3: Robust Primitive Behavior (Passed Assertions)
- Running the newly authored stress harness `src/components/ui/stress.test.tsx` (39/40 passing tests) confirmed:
  - `Button.tsx`: Correctly disables click events on both `disabled` and `loading` states (`aria-busy="true"`), renders custom `loadingText`, supports left/right icons, applies `fullWidth`, and forwards `ref` to `HTMLButtonElement`.
  - `Badge.tsx`: Renders all 6 variants (`success`, `warning`, `danger`, `info`, `neutral`, `accent`), pulsing indicator dot, pill vs block formatting, and forwards `ref` to `HTMLSpanElement`.
  - `Input.tsx`: Correctly sets `aria-invalid` and `aria-describedby` pointing to error text ID; displays helper text when error is absent; renders and fires `onClear` only when non-empty and non-disabled; disables input on `disabled`; forwards `ref` to `HTMLInputElement`.
  - `Modal.tsx`: Locks body scroll on open (`document.body.style.overflow = 'hidden'`) and restores it on close/unmount; dismisses on `Escape` when `closeOnEsc=true`; ignores `Escape` when `closeOnEsc=false`; closes on backdrop click when `closeOnBackdropClick=true`; stops click propagation from dialog body; toggles close button visibility.
  - `Drawer.tsx`: Locks body scroll; dismisses on `Escape`; handles backdrop clicks; supports left and right slide-in configurations (`left-0 border-r` vs `right-0 border-l`).
  - `Card.tsx`: Supports both composite shorthand props (`title`, `subtitle`, `icon`, `actions`, `footer`, `hoverable`) and manual subcomponent composition (`CardHeader`, `CardTitle`, `CardDescription`, `CardActions`, `CardBody`, `CardFooter`) with ref forwarding.
  - `lib/theme.ts`: Applies all 25 theme definitions without runtime exceptions or missing CSS variables; accurately toggles `.dark` and `.light` classes on extreme high-contrast presets (`lights-out`, `paper`, `matrix`, `terminal`).

### Observation 4: Build & TypeScript Integrity
- `cd Zepwire.Web && npx vite build`: Completed with exit code 0 (`✓ built in 2.11s`).
- `cd Zepwire.Web && npx tsc --noEmit`: Completed with exit code 0 (zero TypeScript errors).

---

## 2. Logic Chain

1. **Contract Requirement**: `ORIGINAL_REQUEST.md` states in Acceptance Criteria:
   > "All existing automated tests and lint checks in Zepwire.Web pass."
   And `DISPATCH.md` instructs:
   > "stress test shared UI primitives (Button, Badge, Input, Modal, Drawer, Card) and CustomSelect with edge cases, escape keys, disabled states, loading spinners, and extreme theme switches."
2. **Defect Inference (Escape Key)**:
   - Observation 1 shows `Modal` and `Drawer` implement `Escape` key dismiss handlers, but `CustomSelect` omits any keyboard listener for `Escape`.
   - Running the empirical stress test in `stress.test.tsx` proves that pressing `Escape` when `CustomSelect` is open leaves the dropdown open in the DOM, violating keyboard accessibility expectations and failing the stress suite.
3. **Defect Inference (ESLint)**:
   - Observation 2 demonstrates that `CustomSelect.tsx` destructured `theme: _theme` without using it, `Topbar.tsx` destructured `currentTab` without using it, and `ui.test.tsx` used `false && 'hidden'` triggering `no-constant-binary-expression`.
   - These lint errors cause `npm run lint` to fail with exit code 1.
4. **Conclusion Support**: Because the worker is required to produce zero test regressions and clean lint/build status across Milestone 1 code, changes must be requested before proceeding to Milestone 2.

---

## 3. Caveats

- Downstream view files (`DashboardView.tsx`, `HardwareDetailsView.tsx`, `ServerConfigView.tsx`, `UserManagementView.tsx`, etc.) are scheduled for Milestones 2 and 3 and were not altered or audited for view-specific tokens in this review.
- The stress test suite `Zepwire.Web/src/components/ui/stress.test.tsx` was co-located in the test directory and passes 39/40 tests; the single failure is the reproduction test for the `CustomSelect` Escape key dismiss defect.

---

## 4. Conclusion

**Verdict: REQUEST_CHANGES**

Milestone 1 has successfully established the core Tailwind v4 token mapping, global styles, and shared UI primitives (`Button`, `Badge`, `Input`, `Modal`, `Drawer`, `Card`), and Vite compilation passes cleanly. However, the worker must address the following concrete defects:

1. **CustomSelect Escape Key Dismiss**: In `Zepwire.Web/src/components/CustomSelect.tsx`, add an effect listening for the `Escape` key when `isOpen` is true to dismiss the dropdown (`setIsOpen(false)`), matching the behavior of `Modal` and `Drawer`.
2. **CustomSelect Unused Variable**: In `Zepwire.Web/src/components/CustomSelect.tsx:43`, remove unused `theme: _theme = 'light'` or avoid creating an unused variable to satisfy `@typescript-eslint/no-unused-vars`.
3. **Topbar Unused Prop**: In `Zepwire.Web/src/components/Topbar.tsx:60`, remove unused `currentTab` from props destructuring.
4. **UI Test Lint Error**: In `Zepwire.Web/src/components/ui/ui.test.tsx:11`, replace `false && 'hidden'` with a non-constant expression or empty string to satisfy `no-constant-binary-expression`.
5. **Topbar Test Unused Import**: In `Zepwire.Web/src/components/Topbar.test.tsx:5`, remove unused `THEMES` import.

Once these fixes are applied, all 40/40 tests in `stress.test.tsx` and 87/87 total project tests will pass cleanly.

---

## 5. Verification Method

To reproduce and verify the findings:

1. **Verify CustomSelect Escape Key Defect**:
   ```bash
   npm --prefix Zepwire.Web test -- --run src/components/ui/stress.test.tsx
   ```
   *Expected Current Output*:
   `FAIL src/components/ui/stress.test.tsx > Milestone 1 Empirical Stress Test Suite > CustomSelect Dropdown Stress & Edge Cases > pressing Escape key when dropdown is open dismisses the dropdown`
   *Invalidation Condition*: When worker adds the `Escape` keydown handler to `CustomSelect.tsx`, this test will pass (40/40 passed).

2. **Verify ESLint Failures**:
   ```bash
   npm --prefix Zepwire.Web run lint
   ```
   *Expected Current Output*: Exit code 1 listing unused variable errors in `CustomSelect.tsx:43`, `Topbar.tsx:60`, and `ui.test.tsx:11`.
   *Invalidation Condition*: When worker removes unused variables and constant binary expression, these errors are resolved.

3. **Verify Build**:
   ```bash
   cd Zepwire.Web && npx vite build
   ```
   *Expected Output*: Exit code 0 with all assets transformed and emitted into `../Server/wwwroot/`.
