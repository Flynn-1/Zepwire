# Explorer M3-3 Dispatch

**Task**: Thoroughly inspect and analyze `Zepwire.Web/src/components/OrganizationView.tsx`, `BrandingView.tsx`, and `ApiKeysView.tsx` (and any related MSP/multi-tenant components) for UI unification into the enterprise SaaS design system.
**Scope**:
1. `OrganizationView.tsx`: organization profile, company details, MSP tenant switcher/settings, and layout cards.
2. `BrandingView.tsx`: logo uploads, theme selection/customization preview, palette controls, and font/color pickers.
3. `ApiKeysView.tsx`: API key generation table, key secret disclosure modal/dialog, revocation flows, permission scopes, copy-to-clipboard buttons, status badges.
4. Identification of AI Slop: check for glow effects, raw borders, inconsistent card paddings, and arbitrary styling.
5. Shared Primitive Mapping: map all buttons, badges, inputs, modals, and cards to `src/components/ui/` primitives and theme CSS variables.
6. Interactive Contracts: list all callbacks, API integrations, and existing tests (`OrganizationView.test.tsx`, etc.) to preserve.

Write your findings to `/Users/sam/Documents/zepwire/.agents/teamwork/teamwork_explorer_m3_3/handoff.md`.
