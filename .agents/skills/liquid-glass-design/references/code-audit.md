# Code audit

> Hand-written companion to `SKILL.md`. Load it when the artifact is source code or a repository rather than screenshots.

Screenshots show what a reviewer saw. Code shows what every build will show, including screens nobody captured. This file lists what to search for, why each match matters, and what replaces it. Every rule cites the guide it comes from; open that guide before you flag anything.

## How to run it

1. **Find the surfaces people will see.** That includes web pages the app opens. A settings, sign-in, or checkout page shown in `SFSafariViewController`, `ASWebAuthenticationSession`, `WKWebView`, Flutter's `url_launcher` or `webview_flutter`, or React Native's `react-native-webview` or `expo-web-browser` is part of the app, even when it lives in another repository. Ask for that repository if you don't have it.
2. **Search, then read.** The patterns below are starting points for a text search. A match is a lead, not a finding: open the file and confirm what it renders.
3. **Report in the `SKILL.md` format**, citing the guide as usual and adding `path:line` for each finding. Mark anything you inferred without running the app as unverified.

## Liquid Glass in code

Load `liquid-glass.md` and apply its review checklist to what the code renders. In code, look for:

| Pattern | Finding |
| --- | --- |
| SwiftUI `glassEffect(...)`, UIKit `UIGlassEffect` in a `UIVisualEffectView`, or AppKit `NSGlassEffectView` on list rows, cells, cards, or backgrounds | Glass in the content layer. `liquid-glass.md › Where the material belongs` |
| More than a few custom glass surfaces on one screen, or glass views nested inside each other without a `GlassEffectContainer` (SwiftUI) or `UIGlassContainerEffect` (UIKit) | Restraint and stacking. `liquid-glass.md › Review checklist`, items 1 and 2 |
| `.clear` glass over text, lists, or plain backgrounds | Variant misuse. `liquid-glass.md › Which variant` |
| Tinted glass, `.buttonStyle(.glassProminent)`, or `UIButton.Configuration.prominentGlass()` on more than one or two actions per view | Color budget. `liquid-glass.md › Color on glass` |
| A solid or semi-opaque background painted under a toolbar or tab bar, such as `toolbarBackground(_:for:)` with an opaque color, an opaque `UIBarAppearance` background, or a full-width colored view behind the bar | Replaces the material and the scroll edge effect. `liquid-glass.md › Review checklist`, item 6 |
| A hand-built tab bar or toolbar (an `HStack` pinned to the bottom, a custom `UIView` bar) where `TabView`, `UITabBarController`, `.toolbar`, or `UIToolbar` would do | Misses the system material and its adaptations |
| Circular corners (`.circular` style, or a plain `border-radius` with no squircle opt-in) on large radii | Reads generic and fights the device shape. Use `.continuous` natively, `corner-shape: squircle` on the web. `liquid-glass.md › Review checklist`, item 7 |
| `UIDesignRequiresCompatibility` set to `YES` in the app's information property list | The app runs in a compatibility mode that shows the previous design. Apple's documentation says to use the key temporarily and that the system ignores it when you build for iOS, iPadOS, Mac Catalyst, or macOS 27 or later. Flag it as High when the project builds with those SDKs, because the redesign it was postponing is already live |
| No branch on `accessibilityReduceTransparency` (SwiftUI) or `UIAccessibility.isReduceTransparencyEnabled` (UIKit) around custom glass or blur | Accessibility states. `liquid-glass.md › Review checklist`, item 5 |
| Flutter `BackdropFilter`, React Native `BlurView`, or CSS `backdrop-filter` imitating glass | Apply the same rules, then the stack's section in `liquid-glass.md › Cross-platform translation` |

Standard system bars, sheets, and controls adopt the material on their own. Prefer removing a custom imitation over tuning it.

## Web glass in code

| Pattern | Finding |
| --- | --- |
| `backdrop-filter` on a scrolling container, list, table, card, or row | Glass in the content layer, and the most expensive place to put it. `web.md › Performance budget` |
| More than 2 visible `backdrop-filter` elements, or blurred area over 20% of the viewport | Over budget. `tokens.md › Web performance budget` |
| `blur(24px)` or `saturate()` above 150% on a large surface | Over budget. `web.md › Performance budget` |
| Animating `filter`, `backdrop-filter`, `background-color`, or `box-shadow` on a glass element | Jank by construction. Animate `transform` and `opacity` only. `web.md › Performance budget` |
| A blurred mask or gradient stacked under a blurred toolbar | Two blur passes where one cheap fade belongs. `web.md › Scroll edge: no second blur pass` |
| Glass with no `prefers-reduced-transparency` or `prefers-contrast` override | Accessibility states missing. `web.md › Accessibility overrides (mandatory)` |
| Hit targets under 44×44 px, or icon-only controls with no `aria-label` | Targets and names. `web.md › Controls, dialogs, and hit areas` |
| Light-only hardcoded colors with no dark values | Broken in dark mode. `tokens.md › Tokens in assets/liquid-glass.css` |
| Circular `border-radius` on large radii with no `corner-shape: squircle` opt-in, or an SVG-mask squircle on a glass surface | Misses continuous curvature, or pays a second raster pass for it. `web.md › Geometry` |
| `backdrop-filter` on every capsule inside an already-blurred bar, or a blurred modal backdrop | Double blur cost. Capsules inside a blurred bar carry no blur of their own; a modal dim is a flat translucent color. `web.md › Performance budget` |
| `transition: background-color`, `filter: brightness()`, or any hover/press animation of `filter`, `background-color`, or `box-shadow` on glass | Jank by construction, including on hover. `web.md › Performance budget` |
| `outline: none` / `focus:outline-none` with no replacement focus style in the same rule | Invisible keyboard focus. `web.md › Accessibility overrides (mandatory)` |
| A clickable `div` row with `onclick`, or status text with no `role="status"` | Not keyboard-activatable, not announced. `web.md › Controls, dialogs, and hit areas` |
| Untrusted strings interpolated into `innerHTML` or template-literal HTML; unpinned CDN scripts; Tailwind utilities that do not exist in the pinned version | Injection risk and silent no-ops. `web.md › Security and dependencies` |
| A sidebar hidden below a breakpoint with no replacement navigation | Small screens left without navigation. `web.md › Typography and content` |
| Effect props (`scale`, `bevelDepth`, `aberration`) on a plain `backdrop-filter` surface, or values outside the ranges in `tokens.md › Glass effects` | The surface cannot do what its props claim, or the effect is over budget. `effects.md › Reviewing effects` |
| Animating effect values (`frost`, `tint`, `scale`, `bevelDepth`, `aberration`), or hover/drag scale with no reduced-motion gate | Jank by construction, and motion that ignores the user's setting. `effects.md › Budgets and accessibility` |
| A refraction component over a scrolling container, list, or video | The backdrop snapshot smears and the pass compounds every frame. `effects.md › Two tracks: CSS approximation and refraction component` |

## What replaces it

| Stack | Glass surface | Notes |
| --- | --- | --- |
| SwiftUI | System toolbars, tab bars, sheets; `glassEffect(_:in:)` for custom controls | Group siblings in one `GlassEffectContainer`; tint only the primary action |
| UIKit | `UIGlassEffect` in a `UIVisualEffectView`; `UIButton.Configuration.glass()` | Prefer standard bars over custom ones |
| AppKit | `NSGlassEffectView` and `NSGlassEffectContainerView` | Prefer standard toolbars and sidebars |
| Flutter | `BackdropFilter` with `ImageFilter.blur` inside `ClipRRect` | Fall back to opaque surfaces under high contrast |
| React Native | `BlurView` (Expo or community) plus a translucent overlay view | Switch to opaque, static bars when Reduce Transparency is on |
| Web | `assets/liquid-glass.css` — opaque first, blur inside `@supports` | Keep to the budget in `tokens.md › Web performance budget` |
