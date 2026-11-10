# BRIEFING — 2026-11-03T06:27:00Z

## Mission
Investigate Zepwire.Web CSS and CustomSelect to produce exact code changes for Tailwind v4 @theme tokens, !important removal, AI slop removal, and dynamic theme refactoring.

## 🔒 My Identity
- Archetype: explorer
- Roles: investigator, synthesizer
- Working directory: /Users/sam/Documents/zepwire/.agents/teamwork/teamwork_explorer_m1_1
- Original parent: b7126dd0-e392-496e-a29d-f1333cb8885b
- Milestone: M1

## 🔒 Key Constraints
- Read-only investigation — do NOT implement directly in project source code
- Provide exact specifications and diffs for index.css, App.css, and CustomSelect.tsx
- Write structured handoff report to handoff.md following 5-component protocol

## Current Parent
- Conversation ID: b7126dd0-e392-496e-a29d-f1333cb8885b
- Updated: 2026-11-03T06:20:00Z

## Investigation State
- **Explored paths**:
  - `Zepwire.Web/src/index.css`: Tailwind v4 `@theme`, `:root` vars, lines 328-425 brute-force overrides, lines 459-508 AI slop & glowing rules.
  - `Zepwire.Web/src/App.css`: Vite starter template styles, verified 0 imports and 0 usage across entire project.
  - `Zepwire.Web/src/components/CustomSelect.tsx`: Audited hardcoded `#1e1e1e`, `#3c3c3c`, `#252526`, `#007acc`, `#04395e`, `#4ec9b0` styles vs dynamic CSS variables.
  - `Zepwire.Web/src/lib/theme.ts`: Verified 24 themes, `:root` variable mapping, dark/light class toggling.
- **Key findings**:
  - `index.css:328-425` brute-force `!important` rules broke theme contrast, inverted slate banners in light mode, and wiped out button/tag colors. Removing them and defining `--color-app`, `--color-surface`, `--color-card`, `--color-border`, etc. in `@theme` alongside a global default `border-color: var(--border)` creates a clean, robust design system.
  - `App.css` is completely unused dead code; safe for immediate deletion.
  - `CustomSelect.tsx` can preserve `theme?: 'light' | 'dark'` interface prop for compatibility while replacing all internal styles with theme variables (`var(--bg-surface)`, `var(--border)`, `var(--input-bg)`, `var(--sidebar-active-bg)`, `var(--sidebar-active-txt)`, `var(--sidebar-active-ind)`).
- **Unexplored areas**: None for M1 scope.

## Key Decisions Made
- Read-only mode active: all suggested patches/code will be provided in report/working dir.
- Generated `proposed_index.css`, `proposed_CustomSelect.tsx`, and `changes.patch` in working folder.
- Retained `theme?: 'light' | 'dark'` prop signature in `CustomSelectProps` as an optional no-op to prevent breaking caller TypeScript contracts.

## Artifact Index
- `handoff.md` — Final 5-component handoff report
- `progress.md` — Liveness heartbeat
- `proposed_index.css` — Complete drop-in replacement for `Zepwire.Web/src/index.css`
- `proposed_CustomSelect.tsx` — Complete drop-in replacement for `Zepwire.Web/src/components/CustomSelect.tsx`
- `changes.patch` — Unified diff patch applicable via git
