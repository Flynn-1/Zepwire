# Liquid Glass on Apple Platforms

> Hand-written companion to `SKILL.md`. Load it when the target is a native Apple app: SwiftUI, UIKit, or AppKit on iOS, iPadOS, or macOS. Standard system components pick up the material and its behavior automatically. Custom elements can adopt the same effects. Verify API symbols against current Apple documentation before relying on them.

## Contents

1. Adoption workflow
2. Design principles
3. Custom elements (SwiftUI)
4. Edge-to-edge content
5. App icon
6. Testing checklist
7. Anti-patterns

## 1. Adoption workflow

Adopting Liquid Glass does not mean rebuilding the app.

1. Build the existing app with the latest Xcode and review what changed on its own.
2. Embrace the visual refresh for materials, controls, and app icons.
3. Provide a universal navigation and search experience across platforms.
4. Make organization and layout consistent with other apps and system experiences.
5. Follow best practices for windows, modals, menus, and toolbars.
6. Test across platforms and window sizes.

Before adding custom glass, **remove custom backgrounds and bar styling** (custom toolbar/tab bar fills, blur views, overlays) that fight the system material. Prefer standard components over rebuilding them.

## 2. Design principles

- Define a layout and navigation structure that puts the most important content in focus.
- Use simple, bold layers for the app icon so it holds up with dimensionality across devices and appearances.
- Be judicious with color in controls and navigation so they stay legible and let content show through.
- Make interface elements fit software and hardware design (concentric corners that follow device and window shape). Use continuous (squircle) curvature for large radii — `.continuous` corner style — not circular arcs.
- Use standard iconography and predictable action placement across platforms.
- Glass lives on the functional layer (navigation, toolbars, controls, sheets). Content stays clean.

## 3. Custom elements (SwiftUI)

For custom controls that need the material. `glassEffect` and related APIs require the iOS 26 / macOS Tahoe SDK; guard with availability checks or fall back (e.g. `.ultraThinMaterial`) when targeting earlier OS versions:

```swift
// One glass element
Text("Now Playing")
    .padding()
    .glassEffect()                                  // default: regular glass, capsule shape

// Explicit variant and shape
Label("Share", systemImage: "square.and.arrow.up")
    .padding()
    .glassEffect(.regular.interactive(), in: .rect(cornerRadius: 16, style: .continuous))

// Tinted, for the single primary action only
Button("Continue") { }
    .buttonStyle(.glassProminent)
    .tint(.blue)

// Standard glass button
Button("Cancel") { }
    .buttonStyle(.glass)
```

Group multiple glass elements in a container so they render together and can morph:

```swift
@Namespace private var ns

GlassEffectContainer(spacing: 24) {
    HStack(spacing: 24) {
        Button("Edit",  systemImage: "pencil") { }
            .glassEffect().glassEffectID("edit", in: ns)
        Button("Share", systemImage: "square.and.arrow.up") { }
            .glassEffect().glassEffectID("share", in: ns)
    }
}
```

Rules:

- Put sibling glass elements inside one `GlassEffectContainer`; never nest glass inside glass.
- Apply `.glassEffect` after layout and appearance modifiers.
- Use `.interactive()` only on elements that respond to touch.
- Use tint to convey meaning (primary action), not decoration.
- Use `glassEffectID` with a shared namespace for morphing transitions between states.
- Prefer system toolbars, tab bars, sheets, and menus. They adopt the material with no code.
- Use `.continuous` corner style for large radii (squircle curvature). Reserve circular corners for small radii and true circles (avatars, dots).

UIKit and AppKit equivalents: `UIGlassEffect` and `UIGlassContainerEffect` in a `UIVisualEffectView`, the `glass()` and `prominentGlass()` configurations of `UIButton`, and `NSGlassEffectView` with `NSGlassEffectContainerView` on macOS. See `references/liquid-glass.md › Cross-platform translation` for the full mapping.

## 4. Edge-to-edge content

From the Landmarks sample:

- Use the **background extension effect** (`backgroundExtensionEffect()`) so content appears to continue beneath a sidebar or inspector.
- Extend horizontal scroll views under a sidebar or inspector for an immersive layout.
- Keep the interface adaptable to changing window sizes (iPad multitasking, macOS resizing).
- Follow platform search conventions instead of inventing a new pattern.

## 5. App icon

Reimagine the icon as simple, bold layers and build it with **Icon Composer**. Verify default, dark, clear, and tinted appearances.

## 6. Testing checklist

1. Builds with the latest Xcode and SDK; no leftover custom bar/background overrides.
2. Check iPhone, iPad, and Mac layouts and window resizing.
3. Light and dark mode, plus Reduce Transparency, Increase Contrast, and Reduce Motion.
4. Legibility of text and icons over varied content behind glass (photos, dense text).
5. Dynamic Type and VoiceOver labels on icon-only controls.
6. Glass appears only on the functional layer; no glass-on-glass.
7. Primary action is the only tinted or prominent control in its group.

## 7. Anti-patterns

- Glass on content (list rows, cards, table cells, body backgrounds).
- Stacking glass on glass, or glass elements outside a shared container when they sit near each other.
- Custom toolbar/tab bar backgrounds that override the system material.
- Tinting every control, or heavy color that blocks content from showing through.
- Rebuilding standard navigation instead of using system components.
- Ignoring accessibility settings that reduce transparency or motion.
