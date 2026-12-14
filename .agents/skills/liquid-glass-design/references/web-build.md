# Web build track

Use this file when the user asks you to create a screen, page, or app UI for the web with a Liquid Glass look. Review requests follow `SKILL.md`. Build requests follow this file.

## Scope

- Output: HTML, CSS, and small JavaScript for the web.
- Look: a frosted-glass approximation of Apple's material. Say so; never claim native refraction, specular rim light, or adaptive tinting from CSS.
- Native code (SwiftUI, UIKit, AppKit) and framework code (Flutter, React Native, Tauri, Electron) are out of scope for building here. For those, take the values from `tokens.md` and the names from `cross-platform.md`.

## Steps

1. **Scope the screen.** Who uses it, what job it does, and whether it must work in light and dark mode. Ask one question only if the job is unclear; otherwise state your assumption and build.
2. **Load the references you need.** Always read `tokens.md`. Then load:
   - Glass rules and variants: `liquid-glass.md`
   - Web budget, geometry, and controls: `web.md`
   - Framework vocabulary, when the page is React, Tailwind, or a desktop webview: `cross-platform.md`
3. **Plan the tokens.** Start from `assets/liquid-glass.css`. Change the accent only if the product needs its own brand color, and then run the contrast check again. Keep the semantic names (`--glass-bg-solid`, `--text-primary`) so the design still reads as a system.
4. **Build two layers.** The content layer uses plain surfaces. Navigation and controls float above it, and only they may use glass (`liquid-glass.md › The two layers`).
5. **Use system patterns before custom ones.** Native `<button>`, `<dialog>` with `showModal()`, and the `popover` attribute for non-modal panels. One or two prominent actions per view. A segmented control for a choice between two to five equal options.
6. **Adapt by layout, not by device.** Switch between narrow and wide layouts by the width of the viewport or container. Respect safe areas, and let text scale with `rem`.
7. **Keep motion short.** Press feedback animates `transform` and `opacity` only, briefly. Everything must still work with reduced motion turned on.
8. **Set effects deliberately.** Frost and tint are CSS-expressible; refraction scale, bevel depth, and aberration need a refraction component. Pick values from `tokens.md › Glass effects`, run the full stack on at most one signature surface, and never animate effect values. See `effects.md`.
8. **Check before you deliver.** Run the checks in "Verify" below.
9. **Deliver.** See "Delivery" below.

## Verify

Run these before you call the work done.

<!-- repository-only -->
In a repository install, the scripts take seconds, and the contrast script must pass:

```bash
node scripts/contrast.mjs <your-stylesheet>.css --tokens references/tokens.md
node scripts/contrast.mjs --fg "#ffffff" --bg "#0067d6"   # a single pair
node scripts/check-refs.mjs
```
<!-- /repository-only -->

- Every text pair must reach 4.5:1 in both color schemes. If a pair fails, change the color, not the size. This skill uses 4.5:1 for all text, which is stricter than Apple's floor for large and bold text (3:1).
- Without the contrast script (the plugin has none), compute each ratio yourself, with a few lines of your own code if you can run any. Check every text color against each background it sits on:
  1. Blend a semi-transparent color onto the color beneath it, per channel: `a × fg + (1 − a) × bg`. Repeat for stacked layers, down to an opaque background. The stylesheet's `--glass-bg` is semi-transparent; check text against `--glass-bg-solid` as the guaranteed worst case.
  2. Linearize each blended channel v, from 0 to 255: `c = v / 255`, then `c ≤ 0.03928 ? c / 12.92 : ((c + 0.055) / 1.055) ^ 2.4`.
  3. Relative luminance, from the linearized channels: `L = 0.2126 R + 0.7152 G + 0.0722 B`.
  4. Ratio: `(L1 + 0.05) / (L2 + 0.05)`, with L1 the lighter color. Report each pair with its ratio.
- Count visible `backdrop-filter` elements: at most 2, total blurred area under 20% of the viewport.
- Every interactive element must have a hit area of at least 44 × 44 px.
- The page must not load fonts, icons, or images from outside the file, unless the user asked for them.
- If you can open the page in a browser, check both color schemes and both widths, toggle Reduce Transparency, Reduce Motion, and Increased Contrast, and look at the console for errors.

## Delivery

- In an artifact, put the whole stylesheet inside one `<style>` tag. Artifacts cannot use `<link>` to a local file.
- Use `assets/example.html` as the starting point when the screen is similar to its floating toolbar, grouped capsule, and prominent action. It is self-contained.
- In two or three sentences, say what you applied. Cite the guide for each decision that comes from Apple, in the form `liquid-glass.md › Color on glass`. Label your own choices as suggestions.

## Rules of thumb for what you build

- One or two prominent actions per view. Use style, not size, to show the preferred choice.
- Button labels start with a verb and say what happens: "Save changes", not "Submit".
- Do not use glass in the content layer, not even for a card "that should look special".
- Do not put color as the only signal for status. Pair it with text or an icon.
- Give every icon-only control an accessible name.
- Do not offer an app-specific light/dark switch to end users. Follow the system setting.

## What does not look like Liquid Glass

Check your output against this list before delivery:

- Glass on rows, cells, cards, lists, or any scrolling container.
- `blur(24px) saturate(190%)` on large surfaces, or more than 2 blurred elements at once.
- A blurred scroll-edge mask stacked under a blurred toolbar.
- Animating blur, background, or shadow on glass.
- Gray text on translucent fills that fails 4.5:1.
- Sub-44px hit targets, missing focus rings, missing safe-area insets.
- Light-only tokens with no dark values.
- Claiming native refraction fidelity from CSS filters.
- Effect props (`scale`, `bevelDepth`, `aberration`) on a surface that is only `backdrop-filter`, or demo effect values copied onto a scrolling production surface.

## Limits

- No Apple logo, no product image, no Apple trademark in an app name.
- No SF font files. Use the system font stack.
- No SF Symbols on the web. Use a free icon set with a stroke weight that matches the text beside it, and name the set you used.
