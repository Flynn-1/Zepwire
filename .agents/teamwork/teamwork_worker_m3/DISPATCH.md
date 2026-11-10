# Milestone 3 Worker Dispatch

**Worker**: `teamwork_worker_m3`
**Milestone**: Milestone 3 — Administration, Server Config & Organization Views Synchronization
**Exclusive Write Boundaries**:
- `Zepwire.Web/src/components/UserManagementView.tsx`
- `Zepwire.Web/src/components/ServerConfigView.tsx`
- `Zepwire.Web/src/components/OrganizationView.tsx`
- `Zepwire.Web/src/components/BrandingView.tsx`
- `Zepwire.Web/src/components/ApiKeysView.tsx`

**Explorer Reports to Read**:
- `/Users/sam/Documents/zepwire/.agents/teamwork/teamwork_explorer_m3_1/handoff.md`
- `/Users/sam/Documents/zepwire/.agents/teamwork/teamwork_explorer_m3_2/handoff.md`
- `/Users/sam/Documents/zepwire/.agents/teamwork/teamwork_explorer_m3_3/handoff.md`
- `/Users/sam/Documents/zepwire/.agents/teamwork/ORIGINAL_REQUEST.md`
- `/Users/sam/Documents/zepwire/PROJECT.md`

**Core Implementation Directives**:
1. `UserManagementView.tsx`:
   - Replace unstyled `text-black bg-amber-400` button (line 1482) with semantic `<Button variant="primary" className="bg-amber-500 hover:bg-amber-600 ...">` while preserving accessible button name `Confirm Reset 2FA`.
   - Migrate 3 ad-hoc dialogs (2FA Reset, Add Member, Reset Password) to shared `<Modal>` with `<Input>`.
   - Migrate status badges and role pills to `<Badge variant="...">`.
   - Retain inline split-screen layout for member details drawer (`lg:col-span-5` / `lg:col-span-7`).
   - Preserve all 11 test contracts in `UserManagementView.test.tsx`.
2. `ServerConfigView.tsx`:
   - Eradicate 74 inline `style={{ ... }}` blocks, 65 raw `sky-*` utilities, 54 raw `slate-*` utilities.
   - Migrate container panels and metric tiles to `<Card>` and sub-cards.
   - Migrate form inputs to `<Input>`, action buttons to `<Button>`, status indicators to `<Badge>`.
   - Migrate Admin Invite OTP modal and Revoke Confirmation modal to `<Modal>`.
   - Preserve all test contracts in `ServerConfigView.test.tsx` (`server-config-subtab-*`, `data-testid="server-config-save-btn"`, etc.).
3. `OrganizationView.tsx`, `BrandingView.tsx`, `ApiKeysView.tsx`:
   - `BrandingView.tsx`: Eliminate hardcoded `bg-white` and `text-slate-900`. Migrate to `<Card>`, `<Input>`, `<Button>`, and `<Modal>` for reset dialog.
   - `ApiKeysView.tsx`: Eliminate off-brand `indigo-600` classes. Migrate modals to `<Modal>` and action triggers to `<Button>`. Preserve `result.secret ?? result.Secret`.
   - `OrganizationView.tsx`: Migrate 3 ad-hoc modals to `<Modal>`, cards to `<Card>`, status pills to `<Badge>`. Preserve `zepwire_org_switched` and `org-subtab-*` data-testids.

**Mandatory Verification**:
Run and report:
- `npm --prefix Zepwire.Web test -- --run`
- `cd Zepwire.Web && npx tsc --noEmit`
- `cd Zepwire.Web && npx eslint src/components/UserManagementView.tsx src/components/ServerConfigView.tsx src/components/OrganizationView.tsx src/components/BrandingView.tsx src/components/ApiKeysView.tsx`
- `cd Zepwire.Web && npx vite build`

## 2026-11-03T10:03:58Z
You are teamwork_worker_m3, responsible for implementing Milestone 3 (Administration, Server Config & Organization Views Synchronization).

MANDATORY: You MUST read /Users/sam/Documents/zepwire/.agents/teamwork/ORIGINAL_REQUEST.md before starting work.
Also read:
- /Users/sam/Documents/zepwire/PROJECT.md
- /Users/sam/Documents/zepwire/.agents/teamwork/teamwork_worker_m3/DISPATCH.md
- /Users/sam/Documents/zepwire/.agents/teamwork/teamwork_explorer_m3_1/handoff.md
- /Users/sam/Documents/zepwire/.agents/teamwork/teamwork_explorer_m3_2/handoff.md
- /Users/sam/Documents/zepwire/.agents/teamwork/teamwork_explorer_m3_3/handoff.md

Your working directory is /Users/sam/Documents/zepwire/.agents/teamwork/teamwork_worker_m3.

MANDATORY INTEGRITY WARNING:
DO NOT CHEAT. All implementations must be genuine. DO NOT hardcode test results, create dummy/facade implementations, or circumvent the intended task. A teamwork_auditor will independently verify your work. Integrity violations WILL be detected and your work WILL be rejected.

EXCLUSIVE WRITE BOUNDARIES (You own and may modify these files exclusively):
- Zepwire.Web/src/components/UserManagementView.tsx
- Zepwire.Web/src/components/ServerConfigView.tsx
- Zepwire.Web/src/components/OrganizationView.tsx
- Zepwire.Web/src/components/BrandingView.tsx
- Zepwire.Web/src/components/ApiKeysView.tsx


## 2026-11-03T10:21:57Z
**Context**: Milestone 3 Implementation Status Check
**Content**: Checking in on your progress across `UserManagementView.tsx`, `ServerConfigView.tsx`, `OrganizationView.tsx`, `BrandingView.tsx`, and `ApiKeysView.tsx`. Please update your `progress.md` with current stage and let me know your current status.
**Action**: Please report current status and next steps.
