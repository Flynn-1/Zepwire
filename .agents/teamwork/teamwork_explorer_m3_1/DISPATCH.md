# Explorer M3-1 Dispatch

**Task**: Thoroughly inspect and analyze `Zepwire.Web/src/components/UserManagementView.tsx` and related user management components for UI unification into the enterprise SaaS design system.
**Scope**:
1. User Directory Table, Search/Filter toolbar, Status badges, and Action buttons.
2. User Details / Member Inspector Drawer: examine styling, form fields, action buttons, role badges.
3. Add User / Edit User Modal: examine modal backdrop, inputs, validation messages, submit/cancel buttons.
4. RBAC Permission Matrix & Role Checkboxes: check styling, contrast in dark/light mode, table layout.
5. 2FA Reset Dialog & Button: specifically check the unstyled `text-black bg-amber-400` button or any similar raw colors, and identify how to replace with semantic tokens (`Badge`, `Button` with warning or outline variants).
6. Verify existing tests for UserManagement (e.g. `UserManagementView.test.tsx` or similar) and list any interactive contracts to preserve.

Write your findings to `/Users/sam/Documents/zepwire/.agents/teamwork/teamwork_explorer_m3_1/handoff.md`.

## 2026-11-03T09:53:15Z
[Message] timestamp=2026-11-03T09:53:15Z sender=b7126dd0-e392-496e-a29d-f1333cb8885b priority=MESSAGE_PRIORITY_HIGH
You are teamwork_explorer_m3_1, investigating Zepwire.Web/src/components/UserManagementView.tsx for Milestone 3 (Administration, Server Config & Organization Views Synchronization).

MANDATORY: You MUST read /Users/sam/Documents/zepwire/.agents/teamwork/ORIGINAL_REQUEST.md before starting work.
Also read /Users/sam/Documents/zepwire/PROJECT.md and your dispatch at /Users/sam/Documents/zepwire/.agents/teamwork/teamwork_explorer_m3_1/DISPATCH.md.

Your working directory is /Users/sam/Documents/zepwire/.agents/teamwork/teamwork_explorer_m3_1.

Your investigation goals:
1. Carefully read and analyze `Zepwire.Web/src/components/UserManagementView.tsx` (and any subcomponents or related modals/drawers).
2. Examine the Team Directory Table, search/filter bars, status badges, action buttons, pagination controls.
3. Examine the User Details / Member Inspector Drawer: layout, inputs, action buttons, role indicators.
4. Examine the Add/Edit User Modal and invitations flow: modal backdrop, inputs, buttons.
5. Examine the RBAC Permission Matrix & checkboxes: layout, dark/light contrast, header styling.
6. Specifically inspect the 2FA Reset Dialog & button (look for unstyled `text-black bg-amber-400` button or other raw colors) and document how to harmonize with `<Button variant="warning">` or `<Badge>` semantic tokens.
7. Identify all hardcoded colors, raw Tailwind utilities, and replace them with semantic tokens (`var(--bg-surface)`, `var(--border)`, `var(--text-primary)`, `var(--text-muted)`, etc.) and UI primitives (`Button`, `Badge`, `Input`, `Modal`, `Drawer`, `Card`).
8. Identify existing tests in `Zepwire.Web` related to UserManagement and list all functional contracts/callbacks that MUST be preserved.
9. Write a comprehensive, structured handoff report to `/Users/sam/Documents/zepwire/.agents/teamwork/teamwork_explorer_m3_1/handoff.md` and send a message back to parent upon completion.
