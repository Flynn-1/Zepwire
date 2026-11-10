# Dispatch: teamwork_worker_m1_iter2 (Milestone 1 Iteration 2 Implementation)

## Objective
Implement the concrete fixes formulated by the 3 Explorers to resolve all Milestone 1 gate issues:

1. **`Zepwire.Web/src/components/CustomSelect.tsx`**:
   - Add Escape keydown listener when `isOpen` is true:
     ```tsx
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
     ```
   - Fix placeholder fallback on empty value (line 150):
     ```tsx
     const selectedOption = useMemo(() => {
       const valLower = (value || '').trim().toLowerCase();
       const found = options.find(o => o.value.trim().toLowerCase() === valLower);
       if (found) return found;
       if (value) return { value, label: value };
       return { value: '', label: placeholder };
     }, [options, value, placeholder]);
     ```
   - Remove unused `theme: _theme = 'light'` from parameter destructuring.

2. **`Zepwire.Web/src/components/Topbar.tsx`**:
   - Remove unused `currentTab` from props destructuring (lines 57-67).
   - In `handleCreateOrg`, type as `e?: React.SyntheticEvent`:
     ```tsx
     const handleCreateOrg = async (e?: React.SyntheticEvent) => {
       e?.preventDefault();
       if (!newOrgName.trim()) return;
       setCreatingOrg(true);
       ...
     ```
   - In lines 836-842, remove `as any`:
     ```tsx
     <Button
       variant="primary"
       onClick={handleCreateOrg}
       disabled={creatingOrg || !newOrgName.trim()}
       loading={creatingOrg}
     >
     ```

3. **`Zepwire.Web/src/components/ui/ui.test.tsx`**:
   - Replace constant binary expression on line 11:
     ```tsx
     const isHidden = false;
     expect(cn('text-red-500', isHidden && 'hidden', undefined, null, 'text-blue-500')).toBe('text-red-500 text-blue-500');
     ```

4. **`Zepwire.Web/src/components/Topbar.test.tsx`**:
   - Remove unused `THEMES` from import on line 5:
     ```tsx
     import { applyTheme } from '../lib/theme';
     ```
   - Replace `(api.getAllOrganizations as any)` and `(api.getDeviceGroupsForOrg as any)` with `vi.mocked(...)`:
     ```tsx
     vi.mocked(api.getAllOrganizations).mockResolvedValue(mockMultiOrgData);
     vi.mocked(api.getDeviceGroupsForOrg).mockResolvedValue([
       { id: 'grp-1', name: 'Engineering' },
       { id: 'grp-2', name: 'Design' },
     ]);
     ```

## Verification Requirements
Run the following commands and record outputs in your handoff report:
1. `npm --prefix Zepwire.Web test -- --run` -> All 87+ tests must pass across all test suites (including 40/40 in `stress.test.tsx`).
2. `cd Zepwire.Web && npx eslint src/components/CustomSelect.tsx src/components/Topbar.tsx src/components/ui/ui.test.tsx src/components/Topbar.test.tsx src/App.tsx src/components/Sidebar.tsx src/components/ui/` -> Must exit 0 with 0 errors.
3. `cd Zepwire.Web && npx tsc --noEmit` -> Must exit 0 with 0 errors.
4. `cd Zepwire.Web && npx vite build` -> Must exit 0 with 0 errors.

## Mandatory Files Owned Exclusively
- `Zepwire.Web/src/components/CustomSelect.tsx`
- `Zepwire.Web/src/components/Topbar.tsx`
- `Zepwire.Web/src/components/ui/ui.test.tsx`
- `Zepwire.Web/src/components/Topbar.test.tsx`

## MANDATORY INTEGRITY WARNING
DO NOT CHEAT. All implementations must be genuine. DO NOT hardcode test results, create dummy/facade implementations, or circumvent the intended task. A teamwork_auditor will independently verify your work. Integrity violations WILL be detected and your work WILL be rejected.

## Handoff Output
Write your handoff report to:
`/Users/sam/Documents/zepwire/.agents/teamwork/teamwork_worker_m1_iter2/handoff.md`
And send a completion message back to the orchestrator.

## 2026-11-03T07:42:06Z
Read /Users/sam/Documents/zepwire/.agents/teamwork/teamwork_worker_m1_iter2/DISPATCH.md, /Users/sam/Documents/zepwire/.agents/teamwork/ORIGINAL_REQUEST.md, and /Users/sam/Documents/zepwire/PROJECT.md.

Apply the concrete fixes to:
1. Zepwire.Web/src/components/CustomSelect.tsx (Escape key listener, placeholder fallback, remove _theme)
2. Zepwire.Web/src/components/Topbar.tsx (remove currentTab prop, type handleCreateOrg as SyntheticEvent, remove as any)
3. Zepwire.Web/src/components/ui/ui.test.tsx (replace constant binary expression with isHidden variable)
4. Zepwire.Web/src/components/Topbar.test.tsx (remove unused THEMES, use vi.mocked instead of as any)

MANDATORY INTEGRITY WARNING:
DO NOT CHEAT. All implementations must be genuine. DO NOT hardcode test results, create dummy/facade implementations, or circumvent the intended task. A teamwork_auditor will independently verify your work. Integrity violations WILL be detected and your work WILL be rejected.

Run all tests (`npm --prefix Zepwire.Web test -- --run`), lint check, tsc type check, and vite build.
Write your handoff report to /Users/sam/Documents/zepwire/.agents/teamwork/teamwork_worker_m1_iter2/handoff.md and notify orchestrator via send_message.

## 2026-11-03T08:04:29Z
**Context**: Milestone 1 Iteration 2 Implementation
**Content**: Checking in on your progress. How is the implementation and verification of CustomSelect.tsx, Topbar.tsx, ui.test.tsx, and Topbar.test.tsx proceeding? Please update progress.md.
**Action**: Continue implementation, run build and tests, update progress.md and deliver handoff.md once complete.
