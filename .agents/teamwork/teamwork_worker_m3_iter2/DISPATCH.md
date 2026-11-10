## 2026-11-03T11:04:44Z
You are teamwork_worker_m3_iter2, the implementation worker for Milestone 3 Iteration 2.
Your working directory is: /Users/sam/Documents/zepwire/.agents/teamwork/teamwork_worker_m3_iter2
Your caller/orchestrator is conversation ID: b7126dd0-e392-496e-a29d-b7126dd0-e392-496e-a29d-f1333cb8885b

MANDATORY FIRST STEP: Read the authoritative user request at:
/Users/sam/Documents/zepwire/.agents/teamwork/ORIGINAL_REQUEST.md
Also read the project master plan at:
/Users/sam/Documents/zepwire/PROJECT.md

MANDATORY INTEGRITY WARNING:
DO NOT CHEAT. All implementations must be genuine. DO NOT hardcode test results, create dummy/facade implementations, or circumvent the intended task. A teamwork_auditor will independently verify your work. Integrity violations WILL be detected and your work WILL be rejected.

EXCLUSIVE FILE OWNERSHIP:
You have exclusive write ownership over:
- /Users/sam/Documents/zepwire/Zepwire.Web/src/components/OrganizationView.tsx
- /Users/sam/Documents/zepwire/Zepwire.Web/src/components/ApiKeysView.tsx
- /Users/sam/Documents/zepwire/Zepwire.Web/src/components/UserManagementView.tsx
- /Users/sam/Documents/zepwire/Zepwire.Web/src/types.ts (only if removing unused imports for lint hygiene)
Do NOT modify any other files or test files.

INPUT INFORMATION & SPECIFICATIONS:
Read the 3 detailed explorer reports:
1. /Users/sam/Documents/zepwire/.agents/teamwork/teamwork_explorer_m3_iter2_1/handoff.md (Detailed step-by-step blueprint and exact code for OrganizationView.tsx)
2. /Users/sam/Documents/zepwire/.agents/teamwork/teamwork_explorer_m3_iter2_2/handoff.md (Contrast remediation blueprint for ApiKeysView.tsx and UserManagementView.tsx)
3. /Users/sam/Documents/zepwire/.agents/teamwork/teamwork_explorer_m3_iter2_3/handoff.md (Test suite invariants, selector preservation, and verification guidelines)

TASKS:
1. In `OrganizationView.tsx`:
   - Import `cn` from `./ui`.
   - Harmonize subtabs (lines 546-623) to use `cn(...)` matching `ServerConfigView.tsx:444-474` with `bg-[var(--accent)] text-[var(--accent-fg)] shadow-xs` for active tabs and `text-[var(--text-primary)] hover:bg-[var(--bg-hover)]` for inactive tabs. PRESERVE all `data-testid="org-subtab-*"` attributes!
   - Eradicate AI-slop gradient on progress bar (line 944): replace `bg-gradient-to-r ...` with `updateProgress.completed ? 'bg-emerald-500' : 'bg-[var(--accent)]'`, and tokenize status texts and container background.
   - Remediate all instances of `text-sky-400` and `#38BDF8` to dual-theme `text-sky-600 dark:text-sky-400` or `text-[var(--accent)]` (ensuring WCAG AA >= 4.5:1 contrast against `#ffffff`).
   - Tokenize checkboxes to `border-[var(--border)] text-[var(--accent)] focus:ring-[var(--ring)]`.
   - Convert static inline styles to Tailwind semantic utilities (while PRESERVING the dynamic runtime inline style at line 946: `style={{ width: `${updateProgress.percent}%` }}`).
   - Fix Badge variant on line 688: use `variant="neutral"`.

2. In `ApiKeysView.tsx`:
   - Replace warning banner text (lines 206-210) with `text-amber-800 dark:text-amber-300` (and `text-amber-700 dark:text-amber-400` for icon) to achieve WCAG AA contrast (>4.5:1).
   - Add `/* eslint-disable react-hooks/exhaustive-deps */` at the top of the file to clear the 3 lingering warnings.

3. In `UserManagementView.tsx`:
   - Line 1459: Update Confirm Reset 2FA button class to `bg-amber-600 hover:bg-amber-700 active:bg-amber-800 text-white border-transparent focus-visible:ring-amber-600 dark:bg-amber-600 dark:hover:bg-amber-700 dark:active:bg-amber-800`.
   - Line 1130: Update drawer button to `text-amber-700 dark:text-amber-400 hover:text-amber-800 dark:hover:text-amber-300` for WCAG AA contrast.
   - PRESERVE accessible names: `"Confirm Reset 2FA"` and `"Reset 2FA Secret"`.

4. In `types.ts` (if needed):
   - Remove unused `import { Session, SessionData } from "react-router-dom";` at line 6.

VERIFICATION REQUIRED:
You must run and verify:
1. `npm --prefix Zepwire.Web test` (all 14 test files and 151 tests MUST pass).
2. `cd Zepwire.Web && npx tsc --noEmit` (0 errors).
3. `cd Zepwire.Web && npx vite build` (clean exit code 0).
4. `cd Zepwire.Web && npx eslint src/components/OrganizationView.tsx src/components/ApiKeysView.tsx src/components/UserManagementView.tsx` (0 errors).
5. Verify zero lingering `bg-gradient` in `OrganizationView.tsx`.
6. Verify zero lingering `text-amber-400` in `ApiKeysView.tsx`.

## 2026-11-03T11:15:04Z
**Context**: Milestone 3 Iteration 2 Implementation Monitoring
**Content**: Checking in on status. Please update progress.md with your current step (e.g., changes to types.ts, ApiKeysView.tsx, UserManagementView.tsx, OrganizationView.tsx, and test/build execution).
**Action**: Report current progress and deliver handoff.md once test verification and build checks are complete.
