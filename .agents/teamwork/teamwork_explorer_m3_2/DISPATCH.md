# Explorer M3-2 Dispatch

**Task**: Thoroughly inspect and analyze `Zepwire.Web/src/components/ServerConfigView.tsx` for UI unification into the enterprise SaaS design system.
**Scope**:
1. Server Configuration Tabs & Layout: inspect navigation tabs, panel wrappers, cards, and section dividers.
2. Raw Inline Styles & Raw Color Tokens: audit for any raw inline styles (`style={{ ... }}`), raw Tailwind colors (`bg-sky-500`, `text-sky-400`, `bg-blue-600`, etc.) or inconsistent borders/radii, and map them to semantic theme variables / UI primitives (`Card`, `Button`, `Input`, `Badge`).
3. Modals & Dialogs: inspect Admin Invite OTP modal, Revoke Admin dialog, Confirmation prompts, and migrate to shared `<Modal>` primitive.
4. SMTP & Service Diagnostics: inspect SMTP test connection button, status indicators, and form layouts.
5. Interactive Contracts: check existing form inputs, save state handling, toggle switches, and any existing test coverage (`ServerConfigView.test.tsx` or similar).

Write your findings to `/Users/sam/Documents/zepwire/.agents/teamwork/teamwork_explorer_m3_2/handoff.md`.


## 2026-11-03T09:54:16Z
You are teamwork_explorer_m3_2, investigating Zepwire.Web/src/components/ServerConfigView.tsx for Milestone 3 (Administration, Server Config & Organization Views Synchronization).

MANDATORY: You MUST read /Users/sam/Documents/zepwire/.agents/teamwork/ORIGINAL_REQUEST.md before starting work.
Also read /Users/sam/Documents/zepwire/PROJECT.md and your dispatch at /Users/sam/Documents/zepwire/.agents/teamwork/teamwork_explorer_m3_2/DISPATCH.md.

Your working directory is /Users/sam/Documents/zepwire/.agents/teamwork/teamwork_explorer_m3_2.

Your investigation goals:
1. Carefully read and analyze `Zepwire.Web/src/components/ServerConfigView.tsx` (and any related subcomponents/modals).
2. Audit the Server Configuration Tabs & layout (General, Network, Security, SMTP/Email, Admins, etc.).
3. Identify all raw inline styles (`style={{ ... }}`), raw Tailwind colors (`bg-sky-500`, `text-sky-400`, `bg-blue-600`, etc.), or inconsistent borders/radii.
4. Document how to map all panels and tiles to `<Card>`, inputs to `<Input>`, buttons to `<Button>`, and status indicators to `<Badge>`.
5. Examine the Admin Invite OTP modal, Revoke dialog, and confirmation dialogs; document how to migrate them to the shared `<Modal>` primitive.
6. Examine the SMTP test connection flow, diagnostics status indicators, and form layouts.
7. Identify existing tests in `Zepwire.Web` related to ServerConfig and list all functional contracts/callbacks/state transitions that MUST be preserved.
8. Write a comprehensive, structured handoff report to `/Users/sam/Documents/zepwire/.agents/teamwork/teamwork_explorer_m3_2/handoff.md` and send a message back to parent upon completion.
