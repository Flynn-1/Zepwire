# Tokens

Every value this skill gives you, with where it comes from. Check this file before you state a number.

## Source classes

| Class | Meaning | What to do |
| --- | --- | --- |
| **Apple text** | Stated in Apple's published guidance (Human Interface Guidelines, Materials and Color pages, Liquid Glass technology overview). Cite the page and heading. | Treat it as the rule. |
| **Computed** | Calculated from the values in this file with the steps in `web-build.md › Verify`. | Recompute after any change. |
| **Skill suggestion** | Chosen by this skill. Apple gives no number. | Label it as a suggestion when you use it. |
| **Not verifiable here** | Apple publishes the value as an image, or outside the pages this skill summarizes. | Check Apple Design Resources before you ship. |

Checked on 2026-12-13 against Apple's Materials, Color, Layout, and Accessibility guidance and the Liquid Glass technology overview.

## Contrast floors and control sizes

| Value | Source | Class |
| --- | --- | --- |
| Text up to 17 pt needs 4.5:1; text at 18 pt or larger, and bold text, needs 3:1 | Apple Accessibility guidance | Apple text |
| All text at 4.5:1 (this skill's rule) | This file | Skill suggestion, stricter than Apple's floor for large and bold text |
| iOS and iPadOS controls: 44×44 pt default, 28×28 pt minimum | Apple Accessibility guidance | Apple text |
| macOS controls: 28×28 pt default, 20×20 pt minimum | Apple Accessibility guidance | Apple text |
| Web glass controls: 44×44 px minimum hit area | This file | Skill suggestion (pad the hit area, not the visual) |

## Liquid Glass rules with numbers

| Value | Source | Class |
| --- | --- | --- |
| Clear glass over bright content: consider a dark dimming layer at 35% opacity | Apple Materials guidance | Apple text |
| Glass belongs on the functional layer (controls and navigation), never in the content layer | Apple Materials guidance | Apple text |
| Standard materials for the content layer: ultra-thin, thin, regular (default), thick | Apple Materials guidance | Apple text |
| Concentric corners: inner radius = outer radius − padding, clamped at 0 | Apple Layout guidance | Apple text |
| Continuous (squircle) curvature on large radii: `.continuous` natively, `corner-shape: squircle` on the web | Apple Layout guidance (system shapes); web property per CSS Backgrounds 4 | Apple text (native) / Skill suggestion (web opt-in) |

## Web performance budget

These numbers are this skill's guardrails for `backdrop-filter`, which re-rasterizes everything beneath it on every frame. They are suggestions, not Apple specifications — Apple publishes no web budget because the web has no native material.

| Surface | Max blur | Max area | Class |
| --- | --- | --- | --- |
| Small capsule / pill / segmented control | 12px | Small, fixed | Skill suggestion |
| Floating toolbar / header bar | 16px | Height ≤ 64px, one bar per viewport edge | Skill suggestion |
| Sheet / dialog / popover | 20px | One at a time, only while open | Skill suggestion |
| Full-height sidebar | Avoid glass | n/a — solid surface, glass only on the active pill | Skill suggestion |
| Total blurred area | — | < 20% of the viewport, at most 2 visible blurred elements | Skill suggestion |
| Saturation boost | ≤ 150% | — | Skill suggestion |

## Tokens in assets/liquid-glass.css

The table is generated from the stylesheet and matches it value for value.

<!-- repository-only -->
In the repository, `scripts/contrast.mjs --tokens` fails if the two differ.
<!-- /repository-only -->

| Token | Light | Dark | Source class | Checked | Note |
| --- | --- | --- | --- | --- | --- |
| `--canvas` | `#f2f3f7` | `#0b0d12` | Skill suggestion | 2026-12-13 | Ambient page background behind content. |
| `--surface` | `#ffffff` | `#161a24` | Skill suggestion | 2026-12-13 | Content-layer surface. Never glass. |
| `--surface-2` | `#eceef3` | `#1e2431` | Skill suggestion | 2026-12-13 | Dividers and secondary fills on content. |
| `--text-primary` | `#111827` | `#f5f5f7` | Computed | 2026-12-13 | Primary text; 16.0:1 on canvas (light), 17.9:1 (dark). |
| `--text-secondary` | `#374151` | `#d1d5db` | Computed | 2026-12-13 | Secondary text; 9.5:1 on the glass solid fallback (light), 11.8:1 (dark). |
| `--text-muted` | `#4b5563` | `#a1a1aa` | Computed | 2026-12-13 | Muted text; 7.0:1 on the glass solid fallback (light), 6.8:1 (dark). |
| `--accent` | `#0071e3` | `#0a84ff` | Skill suggestion | 2026-12-13 | Icon and link accent. Not used for body text. |
| `--accent-fill` | `#0067d6` | `#0066cc` | Computed | 2026-12-13 | Background of the prominent action; white text reaches 5.4:1 (light), 5.6:1 (dark). |
| `--accent-text` | `#0067d6` | `#409cff` | Computed | 2026-12-13 | Blue text on light surfaces; 5.0:1 (light), 6.1:1 (dark) on the glass solid fallback. |
| `--glass-bg` | `rgba(255, 255, 255, 0.88)` | `rgba(22, 26, 36, 0.85)` | Skill suggestion | 2026-12-13 | Translucent fill, only inside the `@supports` blur block. |
| `--glass-bg-solid` | `#f5f6f8` | `#161a24` | Skill suggestion | 2026-12-13 | Opaque fallback. The surface every glass element starts from. |
| `--glass-border` | `rgba(15, 23, 42, 0.09)` | `rgba(255, 255, 255, 0.11)` | Skill suggestion | 2026-12-13 | Hairline edge on glass surfaces. |
| `--glass-highlight` | `rgba(255, 255, 255, 0.9)` | `rgba(255, 255, 255, 0.14)` | Skill suggestion | 2026-12-13 | Top inner highlight. |
| `--glass-shadow` | `0 8px 24px rgba(15, 23, 42, 0.08)` | `0 10px 28px rgba(0, 0, 0, 0.45)` | Skill suggestion | 2026-12-13 | Soft elevation shadow. |
| `--scroll-edge` | `rgba(242, 243, 247, 0.96)` | `rgba(11, 13, 18, 0.96)` | Skill suggestion | 2026-12-13 | Gradient overlay where content meets a bar. No second blur pass. |
| `--glass-tint-fill` | `rgba(0, 103, 214, 0.12)` | `rgba(10, 132, 255, 0.14)` | Skill suggestion | 2026-12-13 | Tint mixed over the frosted fill. Primary action or selected state only. |

## Glass effects

The five separable effects — frost, tint, refraction scale, bevel depth, aberration — are defined in `references/effects.md`. Apple publishes no numbers for them; every value below is a skill suggestion distilled from working refraction demos, checked 2026-12-13.

| Effect | Range | Quiet default | Signature range | CSS track |
|---|---|---|---|---|
| Frost | 0–1 | 0.3–0.5 | 0.5–0.8 | `backdrop-filter` blur; caps in `Web performance budget` above |
| Tint | 0–1 | 0 (neutral) | 0.1–0.25, primary action only | Translucent fill (`--glass-tint-fill`) |
| Refraction scale | 0–80 px | 0 | 24–48 px on small shapes | Not available; refraction component only |
| Bevel depth | 0–40 px | 8–12 px | 10–20 px on pills and bars | Inset highlight plus hairline border |
| Aberration | 0–16 px | 0–2 px | 2–6 px | Not available; refraction component only |

Effect tokens in `assets/liquid-glass.css` (not color pairs, so they are not in the table above): `--glass-frost: 0.4`, `--glass-tint: 0`, `--glass-scale: 0px`, `--glass-bevel: 10px`, `--glass-aberration: 0px`, `--glass-blur-capsule: 12px`, `--glass-blur-bar: 16px`, `--glass-blur-sheet: 20px`, `--glass-saturate: 150%`. The blur and saturation tokens restate the budget caps so a surface cannot drift past them by editing a component.

## Spacing, radii, and motion

| Value | Class | Note |
| --- | --- | --- |
| Spacing scale: 4, 8, 12, 16, 20, 24 px | Skill suggestion | Apple gives no spacing scale. |
| Radii: 8, 16, 28 px; pills 999px; squircle curvature at 16px and up | Skill suggestion | The concentric rule itself is Apple text (see above). |
| Motion: 0.2 s press, `cubic-bezier(0.22, 1, 0.36, 1)` | Skill suggestion | Animate `transform` and `opacity` only. Reduce Motion must still work. |

## Not verifiable here

- Hex and RGB values for Apple's system colors. Apple publishes them as images, so the guidance text has none. The palette in `assets/liquid-glass.css` uses values chosen by this skill.
- Real-device scrolling performance of any web glass surface. Test on a real iOS Safari device and a mid-tier Android before shipping.
- Exact API symbol names on the newest SDKs. Verify against current Apple documentation when precision matters.
