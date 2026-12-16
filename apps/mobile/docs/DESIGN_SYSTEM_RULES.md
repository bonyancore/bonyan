# BONYAN Mobile — Obsidian Liquid v0.2 Design System Rules

> Canonical specification extracted from `apps/mobile/docs/Construction Connect Mobile.html` and implemented in `src/design/tokens/*` & `src/components/ui/*`.

## 1. Visual Identity & Surface Hierarchy

- **Single Dark Theme (`Obsidian Liquid`):**
  - `background` (Canvas): `#090C10`
  - `sunken`: `#0C1117` (inputs, progress tracks)
  - `surface` (Solid): `#10161D` (`SolidSurface` — forms, dense lists, financial rows)
  - `solidGlass`: `#121820` (Android / Reduce Transparency glass fallback)
  - `elevated`: `#161D26` (`ElevatedCard` gradient `#1A222C` → `#141B23` — KPI cards, project/task/approval cards, hero summaries)
  - `raised`: `#1F2833` (pressed, active chips, icon wells)
- **Strict Glass Rule ("Glass is chrome, never content"):**
  - `GlassSurface` (`navigation` / `overlay`) is permitted **only** on `FloatingTabBar`, `AppBar`, `BottomSheet`, `NavigationDrawer`, `Dialog`, and `Toast`.
  - Never render list items, form sections, tables, or paragraphs inside `GlassSurface`. Never exceed 2 glass layers simultaneously on screen.
- **Ember Signal (`#F0A04B`, ink `#1B1206`):**
  - Reserved exclusively for primary CTA buttons, active tab capsule, detached `Create` FAB, active selection ring, and count badges of items *waiting on you*. Never used as a status color.
- **Status Semantics (Icon + Label Mandatory):**
  - `onTrack` / `success` (Mint `#5ED1A1`), `inProgress` / `info` (Glacier `#84B6EB`), `atRisk` / `warning` (Honey `#F4D167`), `blocked` / `danger` (Coral `#F27A6D`).

## 2. Typography & Numerals

- **Families:** `IBM Plex Sans Arabic` (`400`, `500`, `600`) for Arabic prose (+4px line-height, `0` letter-spacing); `Geist` (`400`, `500`, `600`) for English prose and **all Western tabular numerals** (`kpi`, `figure`, `tabular-nums`); `Geist Mono` (`500`) for Latin `overline`.
- **Application:** Always render text through `<Text variant="..." tone="...">`. Never apply raw font families or unscaled sizes directly.

## 3. Arabic-First & RTL Rules

- Default language is Arabic (`defaultLanguage = 'ar'`), RTL enabled via `I18nManager`.
- Logical layout utilities only: `ms-*`, `me-*`, `ps-*`, `pe-*`, `start-*`, `end-*`, `text-start`. Never `left`, `right`, `ml`, `mr`, `pl`, `pr`.
- Directional icons (back chevrons, forward arrows) mirror in RTL; `FloatingTabBar` mirrors tab order and places the detached `Create` FAB on the leading side.
- Money, quantities, dates, percentages, and document codes always use Western digits (`0-9`) with tabular alignment.

## 4. Screen Chrome & Required States

- **Top Bar:** Home tab uses `<AppBar variant="large" ... />` (with company/project switcher pill, drawer trigger, and notifications bell with unread indicator). All stack/detail/list screens use `<AppBar variant="compact" title={...} subtitle={...} onBackPress={() => router.back()} />` without wrapping in an outer `SafeAreaView edges={['top']}` (as `AppBar` handles `insets.top` internally).
- **Bottom Navigation:** Primary tab screens share `<FloatingTabBar>` (4 tabs + detached `64×64` Ember `Create` FAB opening `QuickCreateSheet`). Detail/form stack screens hide the tab bar and provide sticky bottom action bars where appropriate.
- **Every Screen Must Handle:** Loading (`LoadingState`), Empty (`EmptyState`), Error with Retry (`ErrorState`), Offline banner (`OfflineState`), and Permission restriction ("hide, never disable").
