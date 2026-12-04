# Product

<!-- impeccable:product-schema 1 -->

## Platform

web

## Users

Two primary users, one operation seen at two densities:

- **Einsatzleiter (incident commander)** in the ELW / command post, working from a
  laptop or tablet. Coordinates a live search: starts and ends the operation, runs
  team timers, assigns GPS collars, reads radio traffic and notes, watches the map.
  Often under time pressure with several teams in the field at once.
- **Hundeführer (dog handler) in the field**, on a phone during an active search.
  Shares phone-GPS for the human track, reads their assignment, checks the map and
  their search area. Outdoors, frequently in poor light and on a small screen.

Secondary: trainers running practice scenarios and Staffel admins maintaining
personnel, dogs, and drones between operations.

The job to be done: **keep a shared, accurate picture of a live search operation so
the right team gets attention at the right moment — and lose nothing that was
logged.**

## Product Purpose

Einsatzüberwachung.Server is an incident-command system for canine search-and-rescue
teams (Suchhundestaffeln). It provides a shared operational picture of teams and
timers, live GPS tracking of search dogs and handlers' phones, interactive and rubble
(Trümmer) maps, radio messages, notes, scenario-aware checklists, and PDF
after-action reports, plus a Divera 24/7 link and a password-protected trainer area.

Success is operational: the commander can read the operation's state at a glance,
act without friction, and trust that what happened was recorded. The system supports
high-stakes coordination, not casual browsing.

## Positioning

**Unconfirmed inference from `README.md` and the existing product record:** one
shared operational picture connects team status, search areas and tracks, radio, and
notes across command-post and field use. The README also describes an EL view that
queues input during weak or missing connectivity and synchronizes it with its
original timestamp. The user has not confirmed that this is the product's defining
differentiator.

## Operating Context

- The Einsatzleitung coordinates active searches from a command post / ELW, usually
  on a laptop or tablet.
- Hundeführer use a phone outdoors while searching and may have poor light or weak
  mobile coverage.
- Operators need to notice the right team and act under time pressure; preserving
  records matters during and after the operation.
- **Open decision — conflicting repository evidence, not user-confirmed:** `README.md`
  describes Einsatzleitung access through WireGuard VPN and public HTTPS routes for
  team phones. `.github/copilot-instructions.md` says there are no public endpoints.
  Confirm the actual boundary before using this record to change route exposure or
  access scope.

## Capabilities and Constraints

- The existing product record and `README.md` describe live team timers and warnings,
  search areas and tracks on maps, GPS collar and phone tracking, radio and notes,
  scenario checklists, archived operations, PDF reports, Divera integration, and a
  trainer area.
- **Unconfirmed repository evidence:** `README.md` describes offline queuing of radio
  and notes, preserving their original timestamps, and retaining viewed map areas on
  team devices. Confirm these as product guarantees before making them stronger or
  broader in future product copy.
- The current application is an existing Blazor Server web product; mobile use is
  part of the server project. There is no separate mobile application project for
  these views.

## Brand Commitments

- Product name: **Einsatzüberwachung.Server**.
- Existing product-record commitment: calm, professional, authoritative voice;
  plain operational German; direct, unambiguous wording without marketing gloss.
- Existing logo and app-icon assets are in `docs/marke/` and `docs/branding/`.

## Evidence on Hand

- `README.md` documents product capabilities, deployment context, and workflows.
- `docs/GPS_TRACKING_WORKFLOW.md` documents GPS tracking workflows.
- `docs/APP_API.md` documents the app-facing API.
- Existing logo and app-icon files are available under `docs/marke/` and
  `docs/branding/`.
- No customer testimonials, external benchmarks, or other third-party proof are
  established by this record; do not invent them.

## Product Principles

1. Keep one shared, accurate picture of the live operation so the right team receives
   attention at the right moment.
2. Preserve operational records so the team can trust what was logged and use it in
   after-action reporting.
3. Support the same operation at command-post and field densities with consistent
   vocabulary.
4. Reduce cognitive load during high-pressure coordination; raise attention only for
   meaningful operational states.
5. **Unconfirmed implication from the README:** field workflows should remain useful
   through weak or absent connectivity. Confirm the scope of this reliability
   commitment.

## Accessibility & Inclusion

- Team, dog, and timer states must not rely on color alone; provide an additional
  icon, shape, label, or position cue.
- Mobile field views must remain legible outdoors in daylight.
- Target WCAG AA contrast across light and dark themes, including intensity presets.
- Respect `prefers-reduced-motion` for blinking or pulsing alert states.
