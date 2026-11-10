# Milestone 1 - Task: Token Architecture, Global CSS & CustomSelect Harmonization

## Objective
Provide exact, concrete implementation specifications for:
1. `Zepwire.Web/src/index.css`:
   - Tailwind v4 `@theme` block additions for semantic tokens (`--color-surface`, `--color-app`, `--color-card`, `--color-border`, `--color-text-primary`, `--color-text-muted`, `--color-accent`, `--color-accent-fg`, `--color-input`, `--color-hover`, `--color-active`, `--color-ring`).
   - Safe removal of brute-force `!important` utility overrides (`index.css:328-425`) without breaking component layouts.
   - Safe removal of AI slop classes (`.glass-card`, `.glow-input-*`, neon shadows).
2. `Zepwire.Web/src/App.css`:
   - Cleanup/deletion verification (confirm zero dependencies).
3. `Zepwire.Web/src/components/CustomSelect.tsx`:
   - Complete line-by-line refactor plan replacing hardcoded `#1e1e1e`, `#3c3c3c`, `#252526` with CSS variables so CustomSelect works seamlessly across all 24 themes.

## Output
Write report to `/Users/sam/Documents/zepwire/.agents/teamwork/teamwork_explorer_m1_1/handoff.md`.

## 2026-11-03T06:19:50Z
Sender: b7126dd0-e392-496e-a29d-f1333cb8885b
Content:
You are teamwork_explorer_m1_1, working in /Users/sam/Documents/zepwire/.agents/teamwork/teamwork_explorer_m1_1.
Your task is defined in /Users/sam/Documents/zepwire/.agents/teamwork/teamwork_explorer_m1_1/DISPATCH.md.
MANDATORY: Read /Users/sam/Documents/zepwire/.agents/teamwork/ORIGINAL_REQUEST.md and /Users/sam/Documents/zepwire/PROJECT.md before starting.

Investigate Zepwire.Web/src/index.css, App.css, and CustomSelect.tsx. Provide the exact code changes and specifications for Tailwind v4 @theme token registration, removal of brute-force !important overrides and AI slop, and CustomSelect dynamic theme refactor.

Write your report to /Users/sam/Documents/zepwire/.agents/teamwork/teamwork_explorer_m1_1/handoff.md following the Handoff Protocol. Send a message to your parent when done.
