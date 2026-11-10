# Task: Survey Design Tokens, Theme Architecture & Shared Components

Investigate Zepwire.Web's design system, styling architecture, and shared components.

## Target
`Zepwire.Web/` directory

## Objective
1. Investigate how styling and themes are currently implemented:
   - Tailwind config (`tailwind.config.*`), CSS files (`index.css`, etc.), CSS variables.
   - Theme switching implementation (Dark vs Light mode: how it toggles, storage, class vs attribute).
   - Color palette, typography scale, spacing tokens, border radiuses, shadows.
2. Survey all shared UI components (e.g. in `src/components/`, `src/common/`, etc.):
   - Buttons, Badges, Inputs/Form controls, Modal containers, Drawers, Tables, Cards, Tabs.
   - Document their current styling, props, variants, and dark/light mode compatibility.
3. Identify existing token fragmentation and inconsistencies (e.g. hardcoded colors, mismatched border radius, arbitrary spacing, unstyled light mode elements).
4. Recommend a concrete design token standardization and shared component synchronization plan.

## Deliverable
Write your comprehensive report to `/Users/sam/Documents/zepwire/.agents/teamwork/teamwork_explorer_survey_1/handoff.md`.
