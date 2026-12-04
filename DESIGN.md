---
name: Einsatzüberwachung
description: Control-room interface for canine search-and-rescue incident command — operator-themable, intensity-tunable, dark/light.
colors:
  # ── Brand slot: operator-themable (default = NRW preset) ──
  primary: "#A72920"          # NRW deep red (default). Swapped per preset / custom theme.
  secondary: "#404040"        # NRW neutral graphite (default).
  primary-ruhr: "#005D9E"     # Ruhr preset — blue alternative.
  secondary-ruhr: "#FFED00"   # Ruhr preset — yellow alternative.
  on-accent: "#ffffff"        # Text on the filled PRIMARY color — recomputed at runtime from the primary's luminance (dark fill → white, light fill → #0f1720). Works for every preset & custom theme.
  on-secondary: "#ffffff"     # Text on the filled SECONDARY color — same runtime luminance rule (Ruhr yellow → #0f1720).
  # ── Fixed signal anchors: constant across every preset ──
  signal-red: "#E3000F"       # tertiary — alarm / active-indicator anchor.
  signal-green: "#5BB969"     # quaternary — pause / idle anchor.
  # ── Status seeds (mixed with signal-red at runtime) ──
  status-warning: "#d97706"
  status-danger: "#e12431"
  status-info: "#6c7a8b"
  # ── Neutrals (light) ──
  bg: "#f5f7fb"
  surface: "#ffffff"
  surface-2: "#eef3fb"
  border: "#d5deea"
  ink: "#1f2937"
  muted: "#617083"
  heading: "#163253"
  link-blue: "#1f6fbe"
  sidebar-light: "#eef3fb"
  sidebar-dark: "#1c1f26"
  # ── Neutrals (dark) ──
  dark-bg: "#05070c"
  dark-surface: "#1a1d24"
  dark-surface-2: "#2a2d35"
  dark-border: "#323843"
  dark-ink: "#e8edf6"
  dark-muted: "#9aa4b5"
  dark-heading: "#4aa8ff"
typography:
  heading:
    fontFamily: "'Segoe UI', Tahoma, Geneva, Verdana, sans-serif"
    fontWeight: 700
    letterSpacing: "0.01em"
  body:
    fontFamily: "'Segoe UI', Tahoma, Geneva, Verdana, sans-serif"
    fontSize: "16px"
    fontWeight: 400
    lineHeight: 1.6
  label:
    fontFamily: "'Segoe UI', Tahoma, Geneva, Verdana, sans-serif"
    fontWeight: 600
    fontSize: "var(--control-label-font-size)"
  data:
    fontFamily: "'JetBrains Mono', ui-monospace, 'SF Mono', 'Cascadia Code', monospace"
    fontWeight: 500
rounded:
  control: "8px"
  button: "0.55rem"
  tile: "10px"
  card: "var(--theme-border-radius)"
  modal: "20px"
  pill: "999px"
  theme-default: "8px"
spacing:
  control-gap: "var(--control-gap)"
  control-inset: "var(--control-inset)"
  control-padding-block: "var(--control-padding-block)"
  control-padding-inline: "var(--control-padding-inline)"
  control-toolbar-min-size: "var(--control-toolbar-min-size)"
components:
  button-primary:
    backgroundColor: "color-mix(in srgb, {colors.primary} var(--theme-button-fill), var(--ui-surface))"
    textColor: "{colors.on-accent}"
    rounded: "{rounded.button}"
    padding: "var(--control-padding-block) var(--control-padding-inline)"
    height: "var(--control-size)"
  button-primary-hover:
    backgroundColor: "var(--theme-primary)"
    textColor: "{colors.on-accent}"
  button-secondary:
    backgroundColor: "color-mix(in srgb, var(--secondary-color) var(--theme-button-fill), var(--ui-surface))"
    textColor: "var(--ui-text)"
    rounded: "{rounded.button}"
    padding: "var(--control-padding-block) var(--control-padding-inline)"
    height: "var(--control-size)"
  input:
    backgroundColor: "var(--ui-form-bg)"
    textColor: "var(--ui-form-text)"
    rounded: "{rounded.control}"
    padding: "var(--control-padding-block) var(--control-padding-inline)"
    height: "var(--control-size)"
  card:
    backgroundColor: "var(--ui-surface)"
    textColor: "var(--ui-text)"
    rounded: "{rounded.card}"
  badge:
    rounded: "{rounded.pill}"
    padding: "0.35em 0.65em"
  navigation:
    backgroundColor: "var(--ui-sidebar-bg)"
    textColor: "var(--ui-sidebar-text)"
  mission-topbar:
    backgroundColor: "var(--ui-topbar-bg)"
    textColor: "var(--ui-text)"
    padding: "var(--control-padding-block) var(--control-padding-inline)"
---

# Design System: Einsatzüberwachung

## Overview

**Creative North Star: "Das Lagezentrum" (The Situation Room)**

This is a calm command surface. An Einsatzleiter in the ELW reads the whole operation
at a glance — which team, which dog, which timer needs attention — while the interface
stays composed until something genuinely demands a response. The same system folds down
to a Hundeführer's phone in daylight without losing its vocabulary. Design serves the
operation; it is a tool in a high-stakes moment, never a destination.

The system's identity is **not a fixed brand color** — it is the architecture beneath it.
Operators choose a theme preset (NRW deep red, Ruhr blue) or define a custom one. Shared
surfaces derive colors from the two seeds (`--theme-primary`, `--theme-secondary`) through
`color-mix`. A visual-intensity engine supplies three presets: `dezent` (3px tokenized
radii, no tokenized card shadow or transition), `ausgewogen` (8px radii and soft shadow),
and `lebhaft` (14px radii and stronger fills and shadows). Light and dark themes are also
supported. These tokens affect components that consume them, not every feature-specific
surface.

The dedicated Einsatzleitung console keeps its own high-contrast, instrument-panel palette
while using selected theme colors for action and alarm accents. Independent feature styles
may retain their own values and treatments.

It explicitly rejects the **generic Bootstrap admin template** (stock card grids, no voice)
and the **playful, gamified consumer app** (mascots, confetti, toy-rounded everything).
Nothing here should add cognitive load or cry wolf in a high-stakes moment.

**Key Characteristics:**
- **Token-derived, not hue-fixed** — operator-themable primary/secondary, fixed signal anchors.
- **Intensity-tunable** — token-backed surfaces vary color, radius, shadow, and selected transitions.
- **Glanceable** — status is shape and position before it is prose.
- **Quiet by default** — saturated color, motion, and audio are scarce escalation, not decoration.
- **Field-ready** — pointer-aware controls (32px for a fine pointer; at least 44×44 CSS px
  for touch or no-pointer devices), legible outdoors, full dark mode.
- **Responsive command rail** — desktop labels return on hover or keyboard focus; mobile keeps
  full navigation behind a menu control while the mission bar protects status, place, and time.

## Colors

A disciplined palette combines an operator-themable **brand slot** with a fixed
**semantic signal vocabulary**, resolved through light and dark neutral surfaces. The YAML
frontmatter is the normative source for literal color values.

### Primary
- **Einsatz Brand Slot**: the operator-configurable seed. It carries primary actions, the current
  selection, and active brand emphasis. The Ruhr preset or a custom theme can replace the default;
  shared components must never assume the brand is red.
- **Ruhr Blue**: the alternate primary seed in the Ruhr preset.

### Secondary
- **Brand Graphite**: the default secondary seed for neutral controls and secondary actions.
- **Ruhr Yellow**: the alternate secondary seed. Foreground colors are recomputed from luminance
  so custom and preset themes remain legible.

### Tertiary
- **Signal Red**: a fixed anchor that does not change with the selected brand preset. It supports
  the expressive accent control and participates in the runtime hue-mix for alarm and danger states.
- **Signal Green**: a fixed pause/idle anchor.
- **Status colors**: success, warning, danger, info, and pause are exposed as semantic token
  families for text, border, fill, soft fill, and shadow. Their intensity changes with the selected
  visual mode.

### Neutral
- **Paper and Surface**: the app canvas and content panels, each with light and dark values.
- **Cool Panel**: a distinct neutral layer for sidebars, toolbars, and segmented controls.
- **Hairline**: shared border and divider color.
- **Ink and Muted Ink**: primary and supporting text; muted text must maintain readable contrast.
- **Heading Blue**: headings and links remain separate from the brand slot, reserving saturated
  brand emphasis for actions and active states.
- **Sidebar Surface**: a neutral, theme-aware navigation rail rather than a fixed navy surface.

### Named Rules
**The Re-Derivation Rule.** For shared application surfaces, use the appropriate color tokens
(`--theme-*`, `--ui-*`, `--signal-*`, and status `--*-*` tokens) rather than hardcoding palette
colors. Keep feature-specific palettes explicit where the existing surface requires them.

**The Reserved-Brand Rule.** The saturated brand primary appears on primary actions, current
selection, and active state only — never as decoration. Headings use Heading Blue, not the brand.

## Typography

**Display / Heading Font:** 'Segoe UI' (with Tahoma, Geneva, Verdana fallback)
**Body Font:** 'Segoe UI' (same system stack)
**Label Font:** 'Segoe UI' (with Tahoma, Geneva, Verdana fallback)
**Data Font:** 'JetBrains Mono' (with ui-monospace, SF Mono, Cascadia Code fallback)

**Character:** The shared application uses a neutral system sans for UI and reading. Monospaced
type distinguishes operational data such as timers and coordinates. The Einsatzleitung console
is an intentional exception: its dedicated instrument-panel surface uses JetBrains Mono for
both its controls and operational data.

### Hierarchy
- **Heading (h1)** (700, blue `--ui-heading-text`, letter-spacing 0.01em): page and section titles.
- **Title / Card header** (600): panel and card headers; fixed rem scale, not fluid.
- **Body** (400, 16px, line-height 1.6): default reading text; cap prose at 65–75ch.
- **Secondary** (400, 0.8rem, line-height 1.2, `--ui-tile-muted-text`): supporting details and metric labels.
- **Caption** (400, 0.72rem, line-height 1.2, `--ui-tile-muted-text`): compact metadata and transient status.
- **Label** (600, `--control-label-font-size`, currently 0.875rem): form labels. Control
  captions use `--control-caption-font-size` (currently 0.8125rem).
- **Data / Mono** (JetBrains Mono 400–700): timers, coordinates, IDs, radio log — tabular data.

### Named Rules
**The Fixed-Scale Rule.** Ordinary interface text uses role-based fixed sizes rather than
viewport scaling. The home-page clock is a deliberate responsive display exception; control
text remains tied to the control typography tokens.

**The Supporting-Text Tiers Rule.** Use the shared `.monitor-text-secondary` and
`.monitor-text-caption` roles for secondary details and compact metadata; component styles should
control layout, not redefine their typography.

**The Mono-For-Data Rule.** In the shared application, use JetBrains Mono for machine-readable
values (times, coordinates, IDs, radio traffic), not generic prose or controls. The dedicated
Einsatzleitung console is the existing intentional exception and uses the mono face throughout.

## Layout

The application shell uses a full-height sidebar and a flexible, independently scrolling main
area. On desktop, the sidebar is 250px wide and can collapse to a 56px icon rail. Hovering over
or keyboard-focusing the collapsed rail reveals its full labels as an overlay; the main content
does not shift. Below the mobile breakpoint, a menu button opens a full-width navigation panel
below the sidebar header. It restores labels even when the desktop rail was collapsed, and its
height is viewport-bounded with internal scrolling and safe-area padding.

The sticky mission topbar keeps the live status and location ahead of the clock and duration.
At tablet widths, status/place, clock/duration, and the actions trigger share one compact row.
The place text truncates before the clock or actions are pushed onto another row. The action label
gives way to an icon, and the grouped menu opens within the available viewport width. On phone
widths, the clock is hidden to preserve the single status/actions row.

Control sizing follows the primary pointer, not the viewport: fine-pointer devices use a 32px
minimum control height, while coarse-pointer and no-pointer devices use at least 44×44 CSS px
targets for compact controls. Hybrid devices follow their primary pointer. A browser-local
override in Einstellungen → Erscheinungsbild can force automatic, compact (32px), or large
(44px) sizing.

WCAG 2.2 AA SC 2.5.8 requires targets of at least 24×24 CSS px or sufficient spacing, subject
to its exceptions. Multi-line fields may grow; focus indicators must remain visible.

Use the central `--control-size`, `--control-padding-block`, `--control-padding-inline`,
`--control-gap`, `--control-inset`, `--control-font-size`,
`--control-label-font-size`, `--control-caption-font-size`, `--control-line-height`, and
`--control-input-font-size` tokens rather than local fixed sizes. Multi-line fields use
`--control-multiline-min-size`; toolbar controls may use `--control-toolbar-min-size`.
The override changes these central tokens, not component-local dimensions. Increase target
areas through padding, height, or a non-overlapping hit area, never by increasing text size.
Touch input, select, and textarea text is at least 16 CSS px to prevent iOS focus zoom.

Standard checkboxes keep a compact visual indicator sized by `--checkbox-indicator-size`
(18 CSS px) on every device. Their associated label or wrapper supplies a 32×32 CSS px target
for fine pointers and at least 44×44 CSS px for coarse/no-pointer devices. Switch controls keep
their separate switch appearance and sizing.

## Elevation & Depth

**Flat by default, depth on demand.** The shared dashboard panels use `--theme-card-shadow` and
flatten in `dezent`; the theme tokens also adjust shared fills, borders, and transitions. Some
feature-specific surfaces retain independent shadows or motion, so intensity behavior is not
universal across every existing component. New shared surfaces should use the intensity tokens.

### Shadow Vocabulary
- **Panel ambient** (`--theme-card-shadow`): resting elevation for dashboard panels; suppressed
  in `dezent`. Generic `.card` styling currently retains its own baseline shadow.
- **Modal lift** (`box-shadow: 0 20px 60px rgba(0,0,0,0.3)`): dialogs above a `blur(4px)` backdrop.
- **Active glow** (`box-shadow: 0 6px 24px var(--theme-primary-shadow)`): intensity-scaled emphasis,
  strongest in `lebhaft` and suppressed in `dezent`, including running/alarm treatments.

### Named Rules
**The Intensity-Gated Depth Rule.** Any new shadow or glow must be expressed through the intensity
tokens (`--theme-card-shadow`, `--theme-intensity-shadow`) so `dezent` stays truly flat and `lebhaft`
can amplify it. Don't bolt on a literal `box-shadow` that ignores the engine.

## Shapes

Surfaces using `--theme-border-radius` resolve to 3px / 8px / 14px by intensity. Standard buttons
use a fixed `0.55rem` radius, form controls use 8px, and the signature `.theme-accent-btn` uses
8px. Modern modals use a fixed 20px radius; many tiles use a fixed 10px radius. Chips and badges
use a full pill shape (`999px`).

**The Adaptive-Radius Rule.** Use `--theme-border-radius` for shared surfaces that participate in
the intensity system. Preserve fixed radii on established controls and feature-specific surfaces
unless their implementation is deliberately being changed.

## Components

Refined and restrained: calm, legible, input-aware targets, standard affordances done well.

### Buttons
- **Sizing:** normal, small, and large variants use the same control size, padding, and font
  tokens. Standard single-line controls use the active size and grow for their content.
- **Primary:** `color-mix(--theme-primary, surface)` fill scaled by `--theme-button-fill`, `--theme-on-accent`
  text, `--theme-primary-border`. **Hover/Focus:** full-strength primary fill + `0 0 0 0.2rem` brand focus ring.
- **Secondary:** secondary-seed fill with `--ui-text` (kept off the accent so heavily-tinted fills stay legible).
- **Signature — `.theme-accent-btn`:** a primary→signal-red gradient with a tinted shadow; flattens to a soft
  tint in `dezent`. The one deliberately expressive control.

### Chips / Badges
- **Style:** full pill (`border-radius: 999px`). Semantic variants (`text-bg-success/-info/-warning/-danger`)
  pull from the signal vocabulary and re-tune per intensity (faint in `dezent`, solid in `lebhaft`).

### Cards / Containers
- **Background:** `--ui-surface`; headers use the `--ui-card-header-bg` gradient + `--ui-card-header-text`.
- **Shadow Strategy:** Dashboard panels use the intensity-aware panel shadow; generic cards and
  feature-specific surfaces can have independent shadows (see Elevation).
- **Border:** usually 1px `--ui-border`. Padding is component-specific rather than one shared
  header/body value.
- **Monitor Surface:** `.monitor-surface` shares the token border and adaptive radius across the
  summary frame, work panels, and team cards. Choose `--ui-surface` or `--ui-surface-2` by hierarchy;
  use separators rather than nested cards for compact lists.

### Inputs / Fields
- **Style:** `--ui-form-bg`, 1px `--ui-form-border`, and the control size, padding, and input-font
  tokens. Form controls currently use an 8px radius.
- **Focus:** border shifts to `--ui-form-focus-border`; the shared form focus halo is a fixed
  pale-blue glow. Keyboard-focused checkboxes retain a visible outline using `--ui-focus-outline`.
- **Labels:** weight 600; checkbox indicators use `--checkbox-indicator-size`, while their
  associated labels/wrappers and radio controls retain the active pointer-aware target size.

### Navigation
- **Sidebar:** neutral light/dark surface with theme-aware text. The desktop rail can collapse to
  icons and reveal labels on hover or keyboard focus; on mobile, a labeled hamburger trigger opens
  the full navigation panel. The active item uses a tinted background and stronger text; intensity
  changes its contrast without adding a decorative glow or marker.

### Mission Topbar
- **Information order:** live team status and location remain together; clock and elapsed mission
  duration stay visible beside them.
- **Responsive actions:** less-frequent controls live in one grouped popover, rather than competing
  with mission status for horizontal space. The trigger exposes its expanded state and menu
  relationship to assistive technology; the mobile-width popover uses the available screen width.

### Signature — Status & Timer
Team timers ramp Grün → Orange → Rot with optional blink at critical. This is the system's most
load-bearing signal: it **must** carry a second channel (icon/label/position), never hue alone.

## Do's and Don'ts

### Do:
- **Do** drive shared application colors from tokens (`--theme-*`, `--ui-*`, `--signal-*`) so operator
  presets, custom themes, dark mode, and intensity keep working. Preserve explicit feature palettes
  where already established. Test new shared screens under NRW + Ruhr + dark + each intensity.
- **Do** pair every status color with a second channel — icon, shape, label, or position — so red/green-deficient
  users and a phone in sunlight read the same state. The Grün→Orange→Rot timer is the test case.
- **Do** keep the saturated brand primary scarce: actions, current selection, and alarm only.
- **Do** gate new shared-surface shadows and motion behind the intensity engine so `dezent` stays flat and quiet.
- **Do** keep touch targets ≥44×44 CSS px; for fine pointers keep standard controls at 32px
  and meet WCAG 2.2 AA's 24×24 CSS px minimum or spacing exception. Maintain body/muted text
  ≥4.5:1, especially in the mobile field views.
- **Do** keep standard checkbox indicators compact and enlarge their associated clickable labels
  or wrappers instead; preserve a visible keyboard-focus indicator.
- **Do** use JetBrains Mono for data (times, coordinates, IDs, radio log) and the system sans
  for shared UI; the dedicated Einsatzleitung console is the existing mono UI exception.
- **Do** preserve the mission topbar's status/place-first hierarchy at compact widths and put
  secondary controls behind its labeled actions trigger.
- **Do** keep desktop sidebar labels discoverable by both pointer hover and keyboard focus; the
  collapsed rail must not push the main content when it previews its full width.

### Don't:
- **Don't** hardcode shared application palette colors in components or bypass the token layers;
  it breaks theming and dark mode. Preserve established feature-specific palettes.
- **Don't** hardcode control sizes, padding or font sizes in components, or enlarge text
  to enlarge a control; use the central control and typography tokens.
- **Don't** scale a checkbox indicator to the full button/control size; use
  `--checkbox-indicator-size` for its appearance and `--control-size` for its hit area.
- **Don't** rely on color alone to convey team, dog, or timer state.
- **Don't** use the brand red (or any seed) as decoration, or color headings with it — headings are blue.
- **Don't** ship blinking/pulsing alerts without a `prefers-reduced-motion` equivalent that mirrors `dezent`.
- **Don't** reach for a modal as the first answer; exhaust inline and progressive disclosure first.
- **Don't** compress mission status, location, and elapsed time into the same row as every action.
- **Don't** let it drift toward a generic Bootstrap admin template or a playful, gamified consumer app.
