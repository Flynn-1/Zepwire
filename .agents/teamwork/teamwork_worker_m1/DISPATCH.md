# Milestone 1 Task: Design Tokens, Global CSS, Shared UI Primitives & App Shell Synchronization

## Objective
Implement Milestone 1 features per PROJECT.md:
1. **CSS Token Architecture & Cleanup**:
   - Update `Zepwire.Web/src/index.css` using `/Users/sam/Documents/zepwire/.agents/teamwork/teamwork_explorer_m1_1/proposed_index.css`.
   - Remove legacy dead code `Zepwire.Web/src/App.css`.
   - Harmonize `Zepwire.Web/src/components/CustomSelect.tsx` using `/Users/sam/Documents/zepwire/.agents/teamwork/teamwork_explorer_m1_1/proposed_CustomSelect.tsx`.
2. **Shared UI Primitives**:
   - Create `Zepwire.Web/src/components/ui/`:
     - `Button.tsx` (from `/Users/sam/Documents/zepwire/.agents/teamwork/teamwork_explorer_m1_2/proposed_Button.tsx`)
     - `Badge.tsx` (from `/Users/sam/Documents/zepwire/.agents/teamwork/teamwork_explorer_m1_2/proposed_Badge.tsx`)
     - `Input.tsx` (from `/Users/sam/Documents/zepwire/.agents/teamwork/teamwork_explorer_m1_2/proposed_Input.tsx`)
     - `Modal.tsx` (from `/Users/sam/Documents/zepwire/.agents/teamwork/teamwork_explorer_m1_2/proposed_Modal.tsx`)
     - `Drawer.tsx` (from `/Users/sam/Documents/zepwire/.agents/teamwork/teamwork_explorer_m1_2/proposed_Drawer.tsx`)
     - `Card.tsx` (from `/Users/sam/Documents/zepwire/.agents/teamwork/teamwork_explorer_m1_2/proposed_Card.tsx`)
     - `utils.ts` (from `/Users/sam/Documents/zepwire/.agents/teamwork/teamwork_explorer_m1_2/proposed_utils.ts`)
     - `index.ts` (from `/Users/sam/Documents/zepwire/.agents/teamwork/teamwork_explorer_m1_2/proposed_index.ts`)
3. **App Shell Synchronization**:
   - Update `Zepwire.Web/src/App.tsx`, `Sidebar.tsx`, and `Topbar.tsx` per specifications in `/Users/sam/Documents/zepwire/.agents/teamwork/teamwork_explorer_m1_3/handoff.md`.
   - Add the quick theme toggle in `Topbar.tsx` (Sun/Moon button calling `applyTheme`) and harmonize MSP switcher and modals.
4. **Verification**:
   - Run `npm --prefix Zepwire.Web test -- --run` (must pass 25/25 tests).
   - Run `cd Zepwire.Web && npx vite build` (must compile cleanly with 0 errors).

## Output
Write your handoff report to `/Users/sam/Documents/zepwire/.agents/teamwork/teamwork_worker_m1/handoff.md` and send a message when done.


## 2026-11-03T07:18:30Z
**Context**: Milestone 1 Implementation Resume After Server Restart
**Content**: The server was restarted. Please resume your work on Milestone 1. We verified that `Zepwire.Web/src/components/ui/` has been created with all primitives and tests. Please check on the status of `index.css`, `CustomSelect.tsx`, `App.tsx`, `Sidebar.tsx`, and `Topbar.tsx`, run the build and test verification (`npm --prefix Zepwire.Web test -- --run` and `cd Zepwire.Web && npx vite build`), finalize your `handoff.md`, and report back.
**Action**: Resume execution, complete remaining changes, verify tests and build, and submit handoff.md.
