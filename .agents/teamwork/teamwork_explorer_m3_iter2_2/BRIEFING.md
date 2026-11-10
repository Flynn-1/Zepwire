# BRIEFING — 2026-11-03T11:00:00Z

## Mission
Analyze WCAG AA contrast failures in ApiKeysView.tsx (line 210 and related amber/red/muted text) and UserManagementView.tsx (line 1459 2FA reset button/modal), formulate exact dual-theme fix strategies, and ensure test contracts remain satisfied.

## 🔒 My Identity
- Archetype: explorer
- Roles: explorer, investigator, synthesizer
- Working directory: /Users/sam/Documents/zepwire/.agents/teamwork/teamwork_explorer_m3_iter2_2
- Original parent: b7126dd0-e392-496e-a29d-f1333cb8885b
- Milestone: milestone_3_iteration_2

## 🔒 Key Constraints
- Read-only investigation — do NOT implement
- Analyze ApiKeysView.tsx and UserManagementView.tsx contrast issues
- Ensure WCAG AA (>4.5:1) in both light and dark themes
- Verify existing test contracts in UserManagementView.stress.test.tsx and UserManagementView.test.tsx

## Current Parent
- Conversation ID: b7126dd0-e392-496e-a29d-f1333cb8885b
- Updated: not yet

## Investigation State
- **Explored paths**:
  - `Zepwire.Web/src/components/ApiKeysView.tsx`: lines 203-240 (warning banner, contrast of text-amber-400 and text-amber-500, other color usages)
  - `Zepwire.Web/src/components/UserManagementView.tsx`: line 1459 (Confirm Reset 2FA button), line 1130 (Reset 2FA Secret drawer button), line 1024 (table quick reset)
  - `Zepwire.Web/src/components/UserManagementView.test.tsx`: line 216 (`Confirm Reset 2FA`)
  - `Zepwire.Web/src/components/UserManagementView.stress.test.tsx`: lines 198, 206, 246 (`Reset 2FA Secret`, `Confirm Reset 2FA`)
  - `Zepwire.Web/src/components/OrganizationView.stress.test.tsx`: lines 539, 549 (`Warning: Save your API Key Secret now!`, `I have saved the secret`)
  - `Zepwire.Web/src/components/ui/Button.tsx`: lines 20-32 (button variants, className merging)
  - `Zepwire.Web/src/lib/theme.ts`: theme presets and surface colors
- **Key findings**:
  1. `ApiKeysView.tsx:210`: `<p className="text-xs text-amber-400">` has 1.54:1 contrast on `bg-amber-500/10` over `#ffffff` and 1.48:1 over paper `#fdf9f3` (fails WCAG AA 4.5:1).
  2. `ApiKeysView.tsx:206-208`: Heading `<h4>` inherits `text-amber-500`, which has 1.99:1 contrast in light mode (also fails WCAG AA).
  3. Formulated dual-theme fix for `ApiKeysView.tsx:206-210`: `text-amber-800 dark:text-amber-300` (yields 6.56:1 in light mode, 8.52:1 in dark mode, both >4.5:1 WCAG AA).
  4. `UserManagementView.tsx:1459`: `Confirm Reset 2FA` button uses `bg-amber-500` with white text (2.15:1 contrast, below 4.5:1).
  5. Formulated button update for `UserManagementView.tsx:1459`: `bg-amber-600 hover:bg-amber-700 active:bg-amber-800 text-white border-transparent focus-visible:ring-amber-600 dark:bg-amber-600 dark:hover:bg-amber-700 dark:active:bg-amber-800`.
  6. Drawer button `UserManagementView.tsx:1130`: `text-amber-600 dark:text-amber-400` has 3.19:1 contrast in light mode on white surface; updating to `text-amber-700 dark:text-amber-400` yields 5.02:1 (>4.5:1).
  7. All test contracts for accessible names (`"Confirm Reset 2FA"`, `"Reset 2FA Secret"`, `"Warning: Save your API Key Secret now!"`, `"I have saved the secret"`) remain 100% satisfied.
- **Unexplored areas**: None within assigned scope.

## Key Decisions Made
- Recommending `text-amber-800 dark:text-amber-300` for `ApiKeysView.tsx:206-210` banner heading and body text.
- Recommending `bg-amber-600 hover:bg-amber-700 active:bg-amber-800 text-white border-transparent focus-visible:ring-amber-600 dark:bg-amber-600 dark:hover:bg-amber-700 dark:active:bg-amber-800` for `UserManagementView.tsx:1459`.
- Recommending `text-amber-700 dark:text-amber-400 border-amber-500/30 hover:bg-amber-500/10` for `UserManagementView.tsx:1130`.

## Artifact Index
- DISPATCH.md — Dispatch instructions
- BRIEFING.md — Persistent working memory
- progress.md — Liveness heartbeat
- handoff.md — Final handoff report
