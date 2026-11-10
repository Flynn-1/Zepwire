# Challenger M3-2 Dispatch (Organization, Branding & ApiKeys Empirical Verification)

**Task**: Empirically stress-test and challenge `OrganizationView.tsx`, `BrandingView.tsx`, and `ApiKeysView.tsx` against edge cases, regressions, and UI contracts.
**Target Files**:
- `Zepwire.Web/src/components/OrganizationView.tsx`
- `Zepwire.Web/src/components/BrandingView.tsx`
- `Zepwire.Web/src/components/ApiKeysView.tsx`

**Challenge Areas**:
1. Multi-tenant Org Switching: verify `zepwire_org_switched` custom event updates `OrganizationView`, `BrandingView`, and `ApiKeysView`.
2. Sub-tab RBAC gating: verify `org-subtab-branding` and `org-subtab-api-keys` are only accessible to permitted administrators.
3. BrandingView: test logo upload file validation (reject non-PNG or >1MB), reset branding modal confirmation/cancellation, palette customization, dark mode rendering.
4. ApiKeysView: test key creation, secret disclosure single-reveal card, secret casing fallback (`result.secret ?? result.Secret`), delete confirmation modal, copy token action.
5. OrganizationView Modals: test Delete Workspace modal, Provision Workspace modal, Assign Groups modal.

Write an empirical test suite or test cases if needed (e.g. `OrganizationView.stress.test.tsx`), run them, and report findings to `/Users/sam/Documents/zepwire/.agents/teamwork/teamwork_challenger_m3_2/handoff.md` with explicit verdict `APPROVE` or `REQUEST_CHANGES`.

## 2026-11-03T10:37:14Z
[Message] sender=b7126dd0-e392-496e-a29d-f1333cb8885b priority=MESSAGE_PRIORITY_HIGH
You are teamwork_challenger_m3_2, conducting Empirical Stress Testing and Contract Verification for OrganizationView.tsx, BrandingView.tsx, and ApiKeysView.tsx under Milestone 3.

MANDATORY: You MUST read /Users/sam/Documents/zepwire/.agents/teamwork/ORIGINAL_REQUEST.md before starting work.
Also read:
- /Users/sam/Documents/zepwire/PROJECT.md
- /Users/sam/Documents/zepwire/.agents/teamwork/teamwork_challenger_m3_2/DISPATCH.md
- /Users/sam/Documents/zepwire/.agents/teamwork/teamwork_worker_m3/handoff.md

Your working directory is /Users/sam/Documents/zepwire/.agents/teamwork/teamwork_challenger_m3_2.
