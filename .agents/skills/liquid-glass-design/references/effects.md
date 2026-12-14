# Liquid Glass Effects

> Hand-written companion to `SKILL.md`. Load it when a design or build names glass effects — frost, tint, refraction scale, bevel depth, aberration — or when a component API exposes them (for example a React `LiquidGlass` component with `frost`, `tint`, `scale`, `bevelDepth`, and `aberration` props). For the material rules see `liquid-glass.md`; for every number see `tokens.md › Glass effects`.

## Contents

The five effects
Two tracks: CSS approximation and refraction component
Effect ranges and defaults
How the effects compose
Budgets and accessibility
Reviewing effects
Anti-patterns

## The five effects

Liquid Glass is not one knob. It is five separable effects, and a good glass surface sets each one deliberately instead of accepting a preset:

| Effect | What it does | CSS approximation | Refraction component |
|---|---|---|---|
| **Frost** | Blurs and softens whatever sits behind the surface, so content reads as texture, not detail | `backdrop-filter: blur(...) saturate(...)` | A blur pass over the backdrop, scaled by `frost` (0–1) |
| **Tint** | Mixes a color into the surface so it carries meaning or brand | Translucent `background` fill | A color mixed at `tint` opacity (0–1) |
| **Refraction scale** | Bends light at the edge, magnifying or displacing the backdrop near the rim — the "lens" feel | Not available in CSS | Displacement strength, in px (`scale`) |
| **Bevel depth** | Gives the edge a physical thickness: a bright rim on the light side, a darker falloff on the shadow side | `box-shadow: inset ...` highlight plus border | Edge profile depth, in px (`bevelDepth`) |
| **Aberration** | Splits light at the rim into faint color fringes, like real glass | Not available in CSS | Fringe offset, in px (`aberration`) |

Frost and tint exist on every platform. Refraction scale, bevel depth, and aberration are native-material properties: on the web they exist only inside a refraction component (SVG filter, canvas, or WebGL), never in plain CSS. Say which track you are on before you tune anything (`liquid-glass.md › Cross-platform translation`).

## Two tracks: CSS approximation and refraction component

**Track A — CSS approximation (default).** `backdrop-filter` blur plus a translucent fill, a hairline border, and an inset highlight. This is what `assets/liquid-glass.css` ships. It can express frost and tint only. It cannot refract, bevel, or split color, and it must never be described as doing so (`web.md › Reality check`).

**Track B — refraction component.** A dedicated component (for example a React `LiquidGlass` wrapper) that displaces the backdrop with an SVG filter or shader. It can express all five effects, at a real cost: an extra raster pass over the element's area, a backdrop snapshot that must track scrolling content, and no support in browsers without the filter path. Use it only for a signature surface — a hero pill, a draggable lens, a media control — never for bars, lists, or anything that scrolls (`web.md › Performance budget`).

Rules that hold on both tracks:

- **Opaque first.** Every glass surface starts from a solid fallback (`--glass-bg-solid`). Effects are enhancements layered on top, removed entirely under Reduce Transparency.
- **Frost is a budget, not a look.** Blur radius is capped per surface in `tokens.md › Web performance budget`. A refraction component's `frost` value must land inside the same caps; `frost: 1` on a large surface is over budget however it is implemented.
- **Tint is meaning, not decoration.** One tinted primary action per view, at most two. Tinting every control spends the color budget and fails review (`liquid-glass.md › Color on glass`).
- **Bevel is light, not shadow.** Depth comes from the rim highlight and falloff, not from a drop shadow. A heavy outer shadow under a "beveled" surface reads as a card, not glass.
- **Aberration is a fringe, not a rainbow.** Keep it at the low end of its range. Visible color separation across the whole surface is a defect, not an effect.

## Effect ranges and defaults

Skill suggestions, distilled from working refraction demos. Apple publishes no numbers for these; label them as suggestions when you use them (`tokens.md › Glass effects`).

| Effect | Range | Quiet default | Signature range | Notes |
|---|---|---|---|---|
| Frost | 0–1 | 0.3–0.5 | 0.5–0.8 | Maps to blur radius; respect the per-surface caps in `tokens.md › Web performance budget` |
| Tint | 0–1 | 0 (neutral) | 0.1–0.25 on the primary action only | 0 keeps the material colorless; above ~0.3 it stops reading as glass |
| Refraction scale | 0–80 px | 0 (CSS track) | 24–48 px on small shapes | Displacement grows with shape size; large values on large areas are expensive and wobbly |
| Bevel depth | 0–40 px | 8–12 px | 10–20 px on pills and bars | Deeper than ~20 px reads as a solid lens, not a surface |
| Aberration | 0–16 px | 0–2 px | 2–6 px | Above ~8 px the fringe becomes a rainbow edge; keep it a fringe |

Worked examples from real demos, for calibration:

- **Hero navigation pill:** `tint 0.1`, `scale 32`, `bevelDepth 12` — a calm bar over a photo, refraction doing the work, frost left at the component default.
- **Announcement pill:** `tint 0.12`, `scale 24`, `bevelDepth 10`, `aberration 2` — small surface, small numbers.
- **Draggable lens:** `scale 48`, `aberration 14`, `bevelDepth 37`, `frost 0.4`, `tint 0.12` — a demo piece over a static image. These values are a showcase, not a production recipe: the surface is large, the backdrop is static, and nothing scrolls beneath it.

## How the effects compose

- **Frost under everything.** Refraction and bevel read against a frosted backdrop; on a sharp backdrop they look like a sticker. Set frost first, then scale and bevel.
- **Tint last, and lightly.** Tint mixes over the frosted, refracted result. Raise it only to mark the primary action or a selected state.
- **Scale and bevel together.** Refraction without bevel looks like a magnifier; bevel without refraction looks like a flat highlight. Small shapes want both at modest values.
- **Aberration rides the rim.** It follows the refraction edge, so it scales with `scale`. If `scale` is 0, aberration has nothing to split — leave it at 0.
- **One signature surface.** At most one surface per view runs the full five-effect stack. Everything else stays on Track A with frost and tint only (`SKILL.md › Shared principles`).

## Budgets and accessibility

- The web budget still applies on Track B: at most 2 visible blurred or refracted elements, under 20% of the viewport, no glass on scrolling containers (`tokens.md › Web performance budget`). A refraction pass counts as a blur pass.
- Never animate `frost`, `tint`, `scale`, `bevelDepth`, or `aberration` values on a live surface. Motion is `transform` and `opacity` only, briefly, on interaction (`web.md › Performance budget`).
- Under Reduce Transparency, drop frost, refraction, bevel, and aberration entirely and fall back to the solid surface. Under Increase Contrast, strengthen the fill and border. Under Reduce Motion, drop hover/drag scale animation (`web.md › Accessibility overrides (mandatory)`).
- Text on an effected surface must still meet 4.5:1 over the worst-case backdrop. Refraction can locally magnify bright content under a label; if you cannot guarantee the backdrop, raise the fill opacity (`tokens.md › Contrast floors and control sizes`).
- A draggable or hover-scaling glass element needs `useReducedMotion`-style gating: no scale animation when the user prefers reduced motion, and the element stays keyboard-reachable and operable without dragging.

## Reviewing effects

When a design or component exposes effect values, review the values, not just the look:

1. **Name the track.** CSS approximation or refraction component? If the values include `scale`, `bevelDepth`, or `aberration` but the implementation is plain `backdrop-filter`, the surface cannot do what its props claim — flag it.
2. **Check each effect against its range.** Frost over the surface cap, tint above ~0.3, aberration above ~8 px, and bevel deeper than ~20 px on a bar are findings, with the number stated.
3. **Count the signature surfaces.** More than one full-stack surface per view, or a full-stack surface on a scrolling container, is a defect.
4. **Check the fallbacks.** No solid fallback, no Reduce Transparency path, or text that only passes contrast because of the blur — each is a finding (`web.md › Accessibility overrides (mandatory)`).
5. **Check the motion.** Animating effect values, or hover/drag scale with no reduced-motion gate, is a finding (`web.md › Performance budget`).

## Anti-patterns

- `frost: 1` with `scale: 80` on a full-width bar — maximum everything, over budget on every axis.
- Aberration cranked until the rim is a rainbow (`aberration` 14+ on a small pill).
- Tint on every button so the brand color "shows through" — the color budget exists to stop exactly this (`liquid-glass.md › Color on glass`).
- A refraction lens over a scrolling list, or over video — the backdrop snapshot smears and the cost compounds every frame.
- Claiming native refraction, bevel, or aberration from `backdrop-filter` alone.
- Effect values copied from a demo onto a production surface without re-checking the budget — demo values are calibrated for a static image and one draggable shape.
