# Reviewer M3-1 Dispatch (Code Correctness)

**Task**: Thoroughly review code correctness, type safety, test execution, and functional integrity for Milestone 3.
**Target Files**:
- `Zepwire.Web/src/components/UserManagementView.tsx`
- `Zepwire.Web/src/components/ServerConfigView.tsx`
- `Zepwire.Web/src/components/OrganizationView.tsx`
- `Zepwire.Web/src/components/BrandingView.tsx`
- `Zepwire.Web/src/components/ApiKeysView.tsx`

**Review Points**:
1. Run and verify `cd Zepwire.Web && npx tsc --noEmit`.
2. Run and verify `cd Zepwire.Web && npx eslint src/components/UserManagementView.tsx src/components/ServerConfigView.tsx src/components/OrganizationView.tsx src/components/BrandingView.tsx src/components/ApiKeysView.tsx`.
3. Run and verify `npm --prefix Zepwire.Web test -- --run` (all test suites must pass).
4. Run and verify `cd Zepwire.Web && npx vite build`.
5. Verify functional preservation of:
   - 2FA reset flow, button accessible name (`Confirm Reset 2FA`), drawer inline split-screen layout.
   - ServerConfig sub-tab switching (`server-config-subtab-*`), save button (`data-testid="server-config-save-btn"`), OTP invite modal, Revoke admin dialog.
   - Branding file upload and reset confirmation flow.
   - ApiKeys dual-case secret fallback (`result.secret ?? result.Secret`), delete modal, copy token.
   - Organization multi-tenant switching (`zepwire_org_switched` event), sub-tabs (`org-subtab-*`), 3 modals.

Write report to `/Users/sam/Documents/zepwire/.agents/teamwork/teamwork_reviewer_m3_1/handoff.md` with explicit verdict `APPROVE` or `REQUEST_CHANGES`.

## 2026-11-03T10:35:25Z

You are teamwork_reviewer_m3_1, conducting Code Correctness and Functional Review for Milestone 3 (Administration, Server Config & Organization Views Synchronization).

MANDATORY: You MUST read /Users/sam/Documents/zepwire/.agents/teamwork/ORIGINAL_REQUEST.md before starting work.
Also read:
- /Users/sam/Documents/zepwire/PROJECT.md
- /Users/sam/Documents/zepwire/.agents/teamwork/teamwork_reviewer_m3_1/DISPATCH.md
- /Users/sam/Documents/zepwire/.agents/teamwork/teamwork_worker_m3/handoff.md

Your working directory is /Users/sam/Documents/zepwire/.agents/teamwork/teamwork_reviewer_m3_1.

Your review duties:
1. Inspect the 5 modified components:
   - Zepwire.Web/src/components/UserManagementView.tsx
   - Zepwire.Web/src/components/ServerConfigView.tsx
   - Zepwire.Web/src/components/OrganizationView.tsx
   - Zepwire.Web/src/components/BrandingView.tsx
   - Zepwire.Web/src/components/ApiKeysView.tsx
2. Run and verify TypeScript compilation: `cd Zepwire.Web && npx tsc --noEmit`.
3. Run and verify ESLint: `cd Zepwire.Web && npx eslint src/components/UserManagementView.tsx src/components/ServerConfigView.tsx src/components/OrganizationView.tsx src/components/BrandingView.tsx src/components/ApiKeysView.tsx`.
4. Run and verify all tests: `npm --prefix Zepwire.Web test -- --run`.
5. Run and verify production build: `cd Zepwire.Web && npx vite build`.
6. Verify preservation of all interactive contracts (2FA reset button accessible name and flow, split-screen drawer, ServerConfig sub-tabs and save button, Organization switcher and sub-tabs, Branding reset flow, ApiKeys secret disclosure).
7. Write your structured handoff report to /Users/sam/Documents/zepwire/.agents/teamwork/teamwork_reviewer_m3_1/handoff.md with explicit verdict APPROVE or REQUEST_CHANGES, and send a message back to parent.
