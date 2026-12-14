# Liquid Glass for Web: Performance-First

> Hand-written companion to `SKILL.md`. Load it when the target is a website, web app, HTML/CSS, React, or Tailwind. For build steps, see `references/web-build.md`. For every number, see `references/tokens.md`.

## Contents

Reality check
Principles
Adoption workflow
Performance budget
Layer separation
Tokens and surfaces
Geometry
Typography and content
Controls, dialogs, and hit areas
Security and dependencies
Verification
Anti-patterns
References

## Reality check

CSS `backdrop-filter` is a frosted-glass approximation. It cannot reproduce native refraction, specular rim light, or adaptive tinting, and it does not use the optimized OS compositor path. Never claim pixel-authentic native Liquid Glass on the web. Design for a cheap, legible approximation.

## Principles

Apple-derived (from the Liquid Glass overview and HIG themes):

1. **Content first, hierarchy clear.** Glass belongs to navigation and controls only.
2. **Harmony.** Shared radius, spacing, and type scales across every surface.
3. **Consistency.** Same placement for navigation, search, and the primary action on every page and breakpoint.
4. **Judicious color.** Neutral glass; tint only the primary action and selected state.
5. **Standard iconography.** Familiar symbols, consistent size, text labels for anything unfamiliar.
6. **Both appearances are first-class.**

House conventions (sensible defaults, not Apple rules; change them if the product has its own system):

- Spacing scale 4, 8, 12, 16, 20, 24px; icons 20–24px.
- Search as a trailing pill opposite a segmented filter.
- Title Case section headers, not ALL CAPS.
- Destructive actions visually separated from the primary action.

## Adoption workflow

Do not reinvent the interface. Follow this order:

1. Inventory existing components; classify each as functional layer or content layer.
2. Replace custom controls with native/standard elements where possible (`<button>`, `<a>`, `<dialog>`, `popover`, native inputs).
3. Apply tokens, geometry, and typography from sections 4–6.
4. Apply glass only to functional-layer surfaces within the budget in section 2.
5. Verify with section 8. Fix failures before adding more glass.

## Performance budget

`backdrop-filter` re-rasterizes everything painted underneath on every frame. Cost scales with glass area × blur radius, and is worst on iOS Safari.

| Surface | Max blur | Max area | Notes |
|---|---|---|---|
| Small capsule / pill / segmented control | 12px | Small, fixed | Preferred glass surface |
| Floating toolbar / header bar | 16px | Height ≤ 64px | One blurred bar per viewport edge |
| Sheet / dialog / popover | 20px | One at a time, only while open | Remove blur when closed |
| Full-height sidebar | Avoid glass | n/a | Use solid/translucent background; glass only on the active pill |

- Total blurred area **< 20% of the viewport**. At most **2** visible `backdrop-filter` elements at once. Count every capsule and button that sets a blur, not only the big surfaces. Capsules sitting inside an already-blurred bar should have no blur of their own.
- **Allowed exception:** a fixed or sticky bar over content that moves only because the page scrolls beneath it. This is what a floating toolbar is.
- **Never** apply `backdrop-filter` to a scrolling container, list, table, card, or any element whose backdrop moves for another reason (animations, carousels, video).
- Never stack glass on glass. Never put glass on every row/cell/card.
- Never animate `filter`, `backdrop-filter`, `background-color`, or `box-shadow` on glass. Animate only `transform` and `opacity`, briefly, on interaction. This includes hover transitions: do not write `transition: background-color` or `filter: brightness()` hover effects on glass.
- No permanent `will-change` on glass elements.
- `saturate()` ≤ 150%. Surface alpha ≥ 0.85, so blur is an enhancement and not a legibility requirement.
- A backdrop dim behind a modal should be a flat translucent color. Don't blur it.
- **Effects budget.** Frost, tint, refraction scale, bevel depth, and aberration are separable effects (`effects.md`). In CSS only frost (blur) and tint (fill) exist; scale, bevel, and aberration require a refraction component, and that pass counts against this budget exactly like a blur. Keep values in the ranges in `tokens.md › Glass effects`, run the full stack on at most one signature surface, and never animate effect values on a live surface.

## Layer separation

- Glass only on the functional layer: floating nav, toolbars, grouped action capsules, segmented controls, search pills, primary actions, sheets, popovers, toasts.
- Content layer stays clean: grouped lists, hairline dividers, tabular numbers, generous padding. No glass, no heavy shadows.
- Avoid gratuitous KPI card grids, rainbow gradient avatars, and pulsing badges unless data density genuinely requires them. Prefer one typographic telemetry line and clickable rows.

## Tokens and surfaces

Declare the scheme early and on `:root`/`html` (not `body`):

```html
<meta name="color-scheme" content="light dark">
```

The full token set lives in `assets/liquid-glass.css` and is tabled in `references/tokens.md › Tokens in assets/liquid-glass.css`. Every surface token has light and dark values, including scroll-edge and ambient canvas. No light-only hardcoded colors. Respect the OS setting with `prefers-color-scheme`; don't hardcode `class="dark"`. If you add a manual theme toggle, make it override the OS default and flip `color-scheme` on the root element.

Base surface is opaque first; blur is an enhancement only where supported:

```css
.glass {
  background: var(--glass-bg-solid);
  border: 1px solid var(--glass-border);
  box-shadow: inset 0 1px 0 var(--glass-highlight), var(--glass-shadow);
}

@supports ((-webkit-backdrop-filter: blur(1px)) or (backdrop-filter: blur(1px))) {
  .glass {
    background: var(--glass-bg);
    -webkit-backdrop-filter: blur(16px) saturate(150%);
    backdrop-filter: blur(16px) saturate(150%);
  }
}

.glass-capsule {
  border-radius: 999px;
  transition: transform 0.2s cubic-bezier(0.22, 1, 0.36, 1);
}
.glass-capsule:active { transform: scale(0.97); }

/* Tinted glass: primary action or selected state only (effects.md) */
.glass-tinted {
  background: var(--glass-tint-fill);
  border: 1px solid var(--glass-border);
  box-shadow: inset 0 1px 0 var(--glass-highlight), var(--glass-shadow);
}

/* Prominent action: opaque fill, no backdrop blur needed */
.glass-prominent {
  background: var(--accent-fill);
  color: #fff;
  box-shadow: inset 0 1px 0 rgba(255, 255, 255, 0.35), 0 4px 14px rgba(0, 113, 227, 0.32);
}
```

### Accessibility overrides (mandatory)

```css
@media (prefers-reduced-transparency: reduce) {
  .glass, .glass-capsule {
    background: var(--glass-bg-solid);
    -webkit-backdrop-filter: none;
    backdrop-filter: none;
  }
}

@media (prefers-contrast: more) {
  .glass, .glass-capsule {
    background: var(--glass-bg-solid);
    border-width: 2px;
  }
}

@media (prefers-reduced-motion: reduce) {
  .glass-capsule { transition: none; }
  .glass-capsule:active { transform: none; }
}

.glass-capsule:focus-visible,
.glass:focus-visible {
  outline: 2px solid var(--text-primary);
  outline-offset: 2px;
}
```

Never remove an outline (`outline: none`, `focus:outline-none`) unless a visible replacement focus style is provided in the same rule.

### Scroll edge: no second blur pass

Do not stack a blurred mask under a blurred toolbar. Pick one cheap technique:

```css
/* Option A (preferred): fade the scroller with a mask */
.glass-scroll {
  -webkit-mask-image: linear-gradient(to bottom, transparent 0, black 28px);
  mask-image: linear-gradient(to bottom, transparent 0, black 28px);
}

/* Option B: gradient overlay, no filter, token-driven for both modes */
.scroll-edge {
  background: linear-gradient(to bottom, var(--scroll-edge), transparent);
  pointer-events: none;
}
```

### Ambient canvas (cheap, static)

```css
.ambient-canvas {
  background-color: var(--canvas);
  background-image: radial-gradient(at 15% 10%, rgba(0, 113, 227, 0.06), transparent 50%);
}
```

Static gradients only. Never animate them.

## Geometry

Concentric squircle corners: innerRadius = outerRadius − padding, clamped at 0, with continuous (squircle) curvature on large radii. Apple's system shapes are superellipse-like — fuller near the corner than a circular arc. On the web, opt in progressively:

```css
.squircle {
  border-radius: 28px;
}
@supports (corner-shape: squircle) {
  .squircle {
    corner-shape: squircle;
  }
}
```

`corner-shape: squircle` is supported in Chromium 139+; elsewhere the circular `border-radius` remains the fallback, which is acceptable. Never fake a squircle with SVG masks or clip paths on glass surfaces — the mask costs a second raster pass and breaks the blur budget. Pills and capsules (`border-radius: 999px`) are true circles and need no squircle.

| Outer radius | Padding | Inner radius |
|---|---|---|
| 28px | 12px | 16px |
| 20px | 8px | 12px |
| 16px | 8px | 8px |

- Spacing scale: 4, 8, 12, 16, 20, 24px. Pills use `border-radius: 999px`. Large radii (16px and up) use squircle curvature where supported; small radii and true circles stay circular.
- Group related actions in one capsule; separate distinct groups with spacing; the primary CTA gets its own prominent pill at the trailing edge. Do not mix icon-only and text buttons in one shared glass background.
- Inset sheets float from viewport edges with safe-area padding: `inset: max(16px, env(safe-area-inset-top))` etc. per edge.
- Edge-to-edge content: let content extend under floating bars; add `scroll-padding-top` so nothing is hidden.
- Adaptability: test narrow and wide widths. Sidebars collapse to top/bottom bars; inset sheets become full-screen on small viewports. Use container queries where component width varies independently of viewport.

## Typography and content

- Keep primary navigation in the same place on every page. **If a sidebar is hidden below a breakpoint, provide a replacement** (top bar with a menu button opening a `popover`, or a bottom bar). Never leave small screens without navigation.
- System stack: `-apple-system, BlinkMacSystemFont, "SF Pro Text", Inter, sans-serif`; headings `letter-spacing: -0.025em`.
- Section headers in Title Case, never ALL CAPS.
- `font-variant-numeric: tabular-nums` on metrics, counts, quotas, timestamps.
- Text on glass must meet WCAG AA over the worst-case busy backdrop. If it can't be guaranteed, raise surface opacity.

## Controls, dialogs, and hit areas

- Minimum hit target 44×44px for every interactive glass control (pad the hit area, not the visual).
- Icon-only controls require `aria-label`.
- Modals: native `<dialog>` with `showModal()`; style `::backdrop`; `overscroll-behavior: contain` on `dialog:modal` and `dialog::backdrop`. No `role="dialog"`, `aria-modal`, manual focus trap, or Esc handler. Scope display rules with `dialog[open]`.
- Non-modal panels/menus/toasts: use the `popover` attribute, not `<dialog>`.
- **Clickable rows and cards** must be real controls: an `<a>` or `<button>` for the row's main action (a stretched link works), never a bare `div` with `onclick`. They must be reachable and activatable by keyboard.
- Status messages ("Saved") go in a container with `role="status"` so they are announced.
- Style native `<option>` elements for both modes. Use `accent-color` for native checkboxes/radios/sliders.

## Security and dependencies

- **Never interpolate untrusted strings** (names, emails, IDs from users or APIs) into `innerHTML` or template-literal HTML. Use `textContent`, DOM APIs, or escape every value. Escape values placed in attributes and inline handlers too, or use event listeners and `data-` attributes.
- **Pin CDN scripts** to an exact version. The Tailwind Play CDN is for prototypes only; for production, use a build step.
- **Confirm utility classes exist** in the pinned Tailwind version before using them. Fractional or newer utilities (for example `pl-4.5` or `shadow-xs`) silently do nothing on older versions. Prefer values you know are supported, or arbitrary values like `pl-[18px]`.

## Verification

**Checks you can run from the code (do these):**

1. Count elements with `backdrop-filter`, including capsules and buttons: ≤ 2 visible at once, total area < 20% of viewport.
2. Search the CSS for `transition`/`animation` touching `filter`, `backdrop-filter`, `background-color`, or `box-shadow` on glass selectors. None allowed.
3. Confirm `@supports` fallbacks exist and that the reduced-transparency, increased-contrast, and reduced-motion overrides are present.
4. Confirm every surface token has a light and a dark value, and that no component hardcodes light-only colors or `class="dark"`.
5. Search for `outline: none` / `focus:outline-none` without a replacement focus style.
6. Check declared sizes of interactive controls against 44px.
7. Check that sheets and modals use `<dialog>`/`popover`, rows are real links or buttons, small-viewport navigation exists, and no untrusted string reaches `innerHTML`.
8. Narrow/wide viewport pass; safe-area insets respected.

**Checks that need a real device or OS. Report these as Unverified, never as passed:**

- Smooth scrolling with fixed glass on a real iOS Safari device and a mid-tier Android phone (desktop FPS meter is a secondary signal only).
- Behavior with Reduce Transparency, Reduce Motion, Increased Contrast, and dark mode toggled at the OS level.
- Contrast over the busiest real backdrop, in both appearances.
- A keyboard-only and screen-reader pass.

## Anti-patterns

- Glass sidebar + glass toolbar + glass cards simultaneously.
- `blur(24px) saturate(190%)` on large surfaces.
- Blurred scroll-edge mask stacked under a blurred toolbar.
- Glass on rows, cells, list items, or scrolling containers.
- Animating blur, background, or shadow on glass.
- Light-only tokens, or muted text below AA contrast on translucent surfaces.
- Sub-44px hit targets, missing focus rings, missing safe-area insets.
- Blur on every capsule inside an already-blurred bar; hover or press effects that animate `filter`, `background-color`, or `box-shadow`.
- Hardcoded dark mode, light-only tokens, or hardcoded accent hex values in components.
- `focus:outline-none` with no replacement; clickable `div` rows; hidden navigation with no small-screen replacement.
- Untrusted text in `innerHTML`; unpinned CDN scripts; unverified Tailwind utilities.
- Claiming native refraction fidelity from CSS filters.
- Effect values (`scale`, `bevelDepth`, `aberration`) claimed on a plain `backdrop-filter` surface that cannot produce them; frost at maximum on a large surface; aberration cranked into a rainbow rim. See `effects.md › Anti-patterns`.

## References

- Apple Human Interface Guidelines — Liquid Glass and Materials
- Apple Technology Overviews — Liquid Glass; Adopting Liquid Glass
- WWDC25 sessions 219, 284, 310, 323, 356
