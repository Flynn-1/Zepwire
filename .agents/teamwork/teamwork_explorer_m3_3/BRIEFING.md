# BRIEFING — 2026-11-03T09:55:00Z

## Mission
Investigate OrganizationView.tsx, BrandingView.tsx, and ApiKeysView.tsx for Milestone 3 UI/UX synchronization into the enterprise SaaS design system.

## 🔒 My Identity
- Archetype: explorer
- Roles: Teamwork explorer (investigation, analysis, handoff)
- Working directory: /Users/sam/Documents/zepwire/.agents/teamwork/teamwork_explorer_m3_3
- Original parent: b7126dd0-e392-496e-a29d-f1333cb8885b
- Milestone: M3 (Administration, Server Config & Organization Views Synchronization)

## 🔒 Key Constraints
- Read-only investigation — do NOT implement
- Analyze OrganizationView.tsx, BrandingView.tsx, and ApiKeysView.tsx
- Identify AI slop, map to shared UI primitives (`Card`, `Button`, `Badge`, `Input`, `Modal`)
- Verify existing tests and interactive contracts to preserve
- Output handoff.md in working directory and notify parent

## Current Parent
- Conversation ID: b7126dd0-e392-496e-a29d-f1333cb8885b
- Updated: not yet

## Investigation State
- **Explored paths**: `Zepwire.Web/src/components/OrganizationView.tsx`, `BrandingView.tsx`, `ApiKeysView.tsx`, `OrganizationView.test.tsx`, `src/components/ui/` (`Button`, `Badge`, `Input`, `Modal`, `Card`), `src/index.css`.
- **Key findings**:
  1. `OrganizationView.tsx` hosts 4 sub-tabs (`general`, `members`, `branding`, `api-keys`) with strict RBAC gating (`branding:view`, `api-keys:view`, `isOrganizationAdmin`).
  2. Workspace context switching propagates via `zepwire_org_switched` custom events to both embedded `BrandingView` and `ApiKeysView`.
  3. Severe dark-mode defect identified in `BrandingView.tsx`: hardcoded `bg-white`, `text-slate-900`, `bg-slate-50`, `border-slate-200` causes blinding light background in dark modes.
  4. Off-brand palette defect in `ApiKeysView.tsx`: uses `bg-indigo-600` instead of design system theme tokens (`var(--accent)` / `sky-600`).
  5. Ad-hoc custom modals in all three components (`Delete Client Workspace`, `Provision Workspace`, `Assign Groups`, `Reset Branding`, `Error Notice`, `Delete Key`) need migration to `<Modal>`.
  6. All 11 test suites (113 tests) currently pass in `Zepwire.Web`, including `OrganizationView.test.tsx`.
- **Unexplored areas**: None within M3-3 scope.

## Key Decisions Made
- All 6 ad-hoc modals mapped directly to `<Modal>` primitive with standardized headers and footers.
- All primary/secondary/danger action buttons mapped to `<Button>` primitive with built-in loading states.
- All raw inputs mapped to `<Input>`.
- All cards and panels mapped to `<Card>`.
- `zepwire_org_switched` event propagation and `data-testid` hooks (`org-subtab-*`) strictly documented for 100% preservation.

## Artifact Index
- handoff.md — Comprehensive structured handoff report
- progress.md — Liveness and progress tracker
- progress.md — Liveness and progress tracker
