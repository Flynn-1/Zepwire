# Reviewer M3-2 Dispatch (Theme, Anti-Slop & Visual Conformance)

**Task**: Thoroughly review visual design, theme consistency, WCAG AA contrast, and anti-AI-slop quality for Milestone 3.
**Target Files**:
- `Zepwire.Web/src/components/UserManagementView.tsx`
- `Zepwire.Web/src/components/ServerConfigView.tsx`
- `Zepwire.Web/src/components/OrganizationView.tsx`
- `Zepwire.Web/src/components/BrandingView.tsx`
- `Zepwire.Web/src/components/ApiKeysView.tsx`

**Review Points**:
1. Verify eradication of AI slop: scan for any neon glows (`shadow-[`), gratuitous gradients (`bg-gradient`), or backdrop blurs.
2. Verify eradication of all 74 raw inline `style={{ ... }}` blocks, raw `sky-*`, and raw `slate-*` in `ServerConfigView.tsx`.
3. Verify eradication of hardcoded `bg-white`, `text-slate-900`, `bg-slate-50`, `border-slate-200` in `BrandingView.tsx`.
4. Verify eradication of off-brand `indigo-600` in `ApiKeysView.tsx`.
5. Verify semantic design tokens: `bg-[var(--bg-surface)]`, `border-[var(--border)]`, `text-[var(--text-primary)]`, `text-[var(--text-muted)]`, `var(--accent)`.
6. Verify UI primitive adoption: `Button`, `Badge`, `Input`, `Modal`, `Card`.
7. Verify dark and light theme contrast (WCAG AA compliance, >4.5:1 text contrast).

Write report to `/Users/sam/Documents/zepwire/.agents/teamwork/teamwork_reviewer_m3_2/handoff.md` with explicit verdict `APPROVE` or `REQUEST_CHANGES`.

## 2026-11-03T10:35:51Z
You are teamwork_reviewer_m3_2, conducting Theme, Anti-Slop, and Visual Conformance Review for Milestone 3 (Administration, Server Config & Organization Views Synchronization).

MANDATORY: You MUST read /Users/sam/Documents/zepwire/.agents/teamwork/ORIGINAL_REQUEST.md before starting work.
Also read:
- /Users/sam/Documents/zepwire/PROJECT.md
- /Users/sam/Documents/zepwire/.agents/teamwork/teamwork_reviewer_m3_2/DISPATCH.md
- /Users/sam/Documents/zepwire/.agents/teamwork/teamwork_worker_m3/handoff.md

Your working directory is /Users/sam/Documents/zepwire/.agents/teamwork/teamwork_reviewer_m3_2.

Your review duties:
1. Anti-AI Slop Audit: Scan for neon glows (`shadow-[`), gratuitous gradients (`bg-gradient`), or backdrop blurs in the 5 modified components:
   - Zepwire.Web/src/components/UserManagementView.tsx
   - Zepwire.Web/src/components/ServerConfigView.tsx
   - Zepwire.Web/src/components/OrganizationView.tsx
   - Zepwire.Web/src/components/BrandingView.tsx
   - Zepwire.Web/src/components/ApiKeysView.tsx
2. Verify eradication of raw inline styles (`style={{ ... }}`), raw `sky-*`, and raw `slate-*` in ServerConfigView.tsx.
3. Verify eradication of hardcoded `bg-white`, `text-slate-900`, `bg-slate-50`, `border-slate-200` in BrandingView.tsx.
4. Verify eradication of off-brand `indigo-600` in ApiKeysView.tsx.
5. Verify semantic design tokens (`var(--bg-surface)`, `var(--border)`, `var(--text-primary)`, `var(--text-muted)`, `var(--accent)`) and adoption of `<Card>`, `<Button>`, `<Badge>`, `<Input>`, `<Modal>`.
6. Verify WCAG AA contrast (>4.5:1) in both light and dark modes across all views.
7. Run and verify build and tests (`npm test`, `npx tsc --noEmit`, `npx vite build`).
8. Write your structured handoff report to /Users/sam/Documents/zepwire/.agents/teamwork/teamwork_reviewer_m3_2/handoff.md with explicit verdict APPROVE or REQUEST_CHANGES, and send a message back to parent.
