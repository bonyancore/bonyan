# Agent brief: Construction Connect landing page in Next.js

## 1. Your role and goal

You are a senior product designer and front-end engineer. Build the **Construction Connect landing page** (home screen) inside our existing web app, in Next.js, as a premium, interactive, 3D, engineering-style experience.

The page must make a contractor want to try the product. It must show the **problem** (money and admin lost between WhatsApp, calls, Excel and email), the **solution** (one chain of linked records from site request to cash), **what the user gains**, and **why it is better than the alternatives**.

A working prototype exists. Treat it as the **source of truth for concept, copy, behaviour and data**. Port it, then raise the quality. Do not redesign the concept.

- Prototype file: `construction-connect-landing.html` (single file, vanilla JS + three.js). Read all of it first.
- Live preview: https://claude.ai/artifact/JCoF5Y3iuJ2Zq3ywjBfgQ4

## 2. Read these first, in this order

1. The repo `bonyancore/bonyan`: find the web app (likely `apps/web`). Note the Next.js version, router type, package manager, Tailwind or CSS setup, i18n setup, lint and test setup, and **the design tokens (colors, fonts, spacing, radii)**. Reuse what exists. Do not add a second system.
2. The Notion database "Construction Connect" (product plan, specs, visual identity). Use it for facts and wording.
3. The prototype file.

If the repo's tokens differ from the prototype's, **the repo wins**. Map the prototype's token names to the repo's. If the repo has no tokens yet, use the prototype's (section 5) and create them as CSS variables.

## 3. Concept to preserve: "The Site Clock"

The hero is a live control room for a sample 90-day tower job, with two realities running side by side: today's way, and Construction Connect. The user drags a project clock and watches the money.

Hero parts, all driven by **one shared state** (`day`, `playing`, `decision`, `selectedFloor`, `layers`, `explode`):

1. **3D tower**: 8 floors = 8 work packages, built floor by floor as the clock advances.
2. **Cost S-curve**: planned, earned, actual cost (Connect), actual cost as seen today (21-day reporting lag, hatched "not entered yet" zone), alert markers, cursor.
3. **KPIs**: progress, spent, leak with Connect, leak today's way ("unseen" until day 66).
4. **Site feed**: records appear as days pass (REQ, PO, GRN, CERT, ALERT, PAY, REVIEW, FCST).
5. **Decision card**: playback pauses at day 36. The user approves the supplier switch or keeps things as they are. Approve stops the leak at EGP 0.72M. Today's way finds it on day 66 at EGP 4.32M. This shows "AI suggests, you decide".
6. **Clock bar**: play, pause, scrub, event ticks. Scrubbing back before day 36 resets the decision.

Rest of the page, in order: Leak pipeline (5 leaks, patch each), Lifecycle hub (9 stages, "run a purchase through the chain"), Procurement demo (quote ranking, approve, linked records), Savings calculator, Comparison (3 categories vs Construction Connect, with where each fits and breaks), Roles (4 roles, checkable first-10-minutes list), Schedule table, final call to action.

## 4. Stack (verify current versions and licences at install time)

Use what the repo already has. Add only what is needed, and prefer open source.

| Need | Library |
|---|---|
| Framework | Next.js App Router, TypeScript strict, React Server Components for static sections |
| 3D | `three`, `@react-three/fiber`, `@react-three/drei` (Html pins, OrbitControls-style drag, Instances, Line), optional `@react-three/postprocessing` (subtle outline or bloom only) |
| Scroll and sequencing | GSAP + ScrollTrigger (intro, section reveals, scrubbed effects) |
| Micro-interactions | `motion` (Framer Motion) or anime.js for UI state transitions. Pick one and justify it |
| Shared state | Zustand (the Site Clock store) |
| Charts | Hand-written SVG (as in the prototype) or `visx`. No heavy chart suites |
| i18n and RTL | The repo's i18n (else `next-intl`). English and Arabic, `dir` switching, logical CSS properties |
| UI primitives | Radix UI or shadcn/ui. Optionally KokonutUI components as starting points for buttons, tabs, cards. Restyle them to our tokens |
| Smooth scroll | Lenis (optional; must respect reduced motion) |
| Fonts | `next/font`: Big Shoulders Display, IBM Plex Sans, IBM Plex Sans Arabic, IBM Plex Mono, Cairo (Arabic display fallback) |
| Tests | Vitest (model), Playwright (flows) |

Do not add a library for something 20 lines of code can do.

## 5. Design tokens (from the prototype; the repo's tokens override)

Light: paper `#E7EBEE`, paper-2 `#D9E0E6`, surface `#F3F5F7`, ink `#0F1B26`, ink-2 `#465A6E`, rule `#B4C0CB`, steel `#2D607F`, signal `#EF6B1E`, signal-text `#B4460A`, on-signal `#0F1B26`, ok `#2A7A4C`, warn `#A86A08`, crit `#BF3A2B`.

Dark: paper `#0B1721`, paper-2 `#102232`, surface `#122637`, ink `#E8EEF3`, ink-2 `#97A9BA`, rule `#2A435B`, steel `#6DA9D0`, signal `#FF7B33`, signal-text `#FF9150`, on-signal `#0B1721`, ok `#52C285`, warn `#E3A23B`, crit `#FF7A66`.

Rules:
- **Orange (signal) means "spend is running ahead of progress" or "a leak is open".** Never use it as decoration. In 3D, use the same token colors, read from CSS variables, updated on theme change.
- Blueprint grid page background (32px lines at about 32% rule color). Panels: 1px rule border, 4 to 6px radius, no shadows, no gradients (hard stripes for the pipe and hatch are fine).
- Display font for headlines, Plex Sans for body, Plex Mono for codes and numbers. Status is always color **plus a word**.
- Light and dark themes, following the system with a manual toggle.

## 6. Architecture

```
app/[locale]/page.tsx            // server component, composes sections
components/landing/
  hero/ HeroRoom.tsx  TowerCanvas.tsx (client, dynamic import, ssr:false)
        SCurve.tsx  Kpis.tsx  SiteFeed.tsx  DecisionCard.tsx  ClockBar.tsx
        FloorCard.tsx  LayerToolbar.tsx
  LeakPipeline.tsx  LifecycleHub.tsx  ProcurementDemo.tsx
  SavingsCalculator.tsx  Compare.tsx  Roles.tsx  Schedule.tsx  FinalCta.tsx
lib/site-clock/
  model.ts      // pure functions, no React: progress(d), planned(d), leak(d, stopDay), events[]
  store.ts      // Zustand store; playback loop; pause-at-decision rule
  model.test.ts
lib/procurement/ rank.ts (+ tests)   lib/savings/ calc.ts (+ tests)
content/ landing.en.ts  landing.ar.ts   // all copy, typed
```

Keep all numbers and rules in `lib/*` as pure, tested functions. Components only render.

### Model rules (port exactly from the prototype)

- Budget 48,000 (thousand EGP). Progress `A(d) = smoothstep(d/96)`, planned `PV(d) = smoothstep(d/90) * budget`.
- Leak starts day 30 at 120k per day. Connect alert at day 36. Approve stops the leak at day 36 (0.72M). Otherwise it runs to day 66 (4.32M).
- Today's way sees cost with a 21-day lag.
- Delivery trucks arrive near days 5, 24, 45, 70.
- All figures are **illustrative samples**. Label them as such on the page.

## 7. Tower and building spec (this is the centerpiece; go beyond the prototype)

Required, all of it reacting to the clock:

- 8 floors with: slab outline, translucent fill, facade mullions, corner posts, central core that rises, rebar and scaffolding on the in-progress floor, wider foundation, site fence, road, material pallets.
- Tower crane (lattice mast and jib, swinging, trolley, hook and load) that follows the current top floor.
- **Selectable floors** (click, tap, keyboard arrows): highlight, floating pin with the package name (drei `Html`), and a floor card with budget, spend, progress and status chip.
- **Layers**: Facade, MEP (pipe runs), Crew and trucks. **Explode slider** that separates floors to show packages.
- Crew dots working on the active floor. Delivery truck that drives in on delivery days.
- **Alert pin** on the affected floors while a leak is open. Floors affected by the leak turn signal-orange and return to steel when the leak is stopped.
- Drag to rotate with inertia. Gentle idle rotation (off under reduced motion). Pause rendering when off-screen or the tab is hidden.

Ideas to add if time allows (do not break the core first): per-floor Kanban mini-card, a ghost "planned" tower beside the actual tower, supplier trucks coming from the map of quoted suppliers, a time-lapse mode, camera fly-to on floor select, outline post-processing on the selected floor.

Performance: dpr clamp 2, instanced geometry for repeated parts, no per-frame allocations, shared geometries and materials, `frameloop` driven by visibility, 60 fps target on a mid-range laptop and 30+ on a mid-range phone.

## 8. Rest-of-page interactions (port, then polish)

- **Leak pipeline**: five leak points drip on a pipe. Click one to read the cause, press "Patch" to fix it, link to the lifecycle stage that fixes it. When all five are patched, the pipe closes and says so.
- **Lifecycle hub**: 9 nodes around a "shared data model / AI on verified records" core. Click a node for what it does, what it automates, and the records it touches. "Run a purchase through the chain" steps through all nodes.
- **Procurement demo**: material, quantity, need date, budget. "Send request" runs a 4-step agent log, then a ranked quote table (late, over budget, stock short flags), a recommendation, Approve or Reject, and five linked records created on approval.
- **Savings calculator**: six inputs, EGP or SAR, totals, a labour vs material split bar, and hours today vs with Connect. Defaults are placeholders; say so.
- **Compare**: capability table plus a "where it fits / where it breaks" panel per category. Compare **categories, not named products**. Add the disclaimer line.
- **Roles**: four roles; each has a checkable list and a device badge (phone offline, or big screen).
- **Schedule**: the rest of the system as a table.
- Consider extra creative moments between sections using GSAP ScrollTrigger (pinned scene, scrubbed tower assembly on first scroll). Every one must still work without motion.

## 9. Quality bar

- **Accessibility**: WCAG AA contrast in both themes. All controls keyboard-operable with visible focus. Canvas has a text alternative and keyboard floor selection (ArrowUp/Down). Live regions for the decision card and procurement result. `prefers-reduced-motion`: no autoplay, no idle motion, no truck or crew motion, instant transitions.
- **RTL and Arabic**: `dir` follows locale; use logical properties (`margin-inline-start`, `inset-inline-*`); keep charts and the clock bar LTR; Arabic digits in Arabic mode for the clock UI; review Arabic copy for natural wording (colloquial Egyptian tone is welcome in short UI strings, formal in explanations).
- **No WebGL**: show a static, accessible fallback (the S-curve, feed and floor list still work).
- **Performance**: Lighthouse mobile Performance 85+; load three.js and the canvas lazily; no layout shift; fonts via `next/font`.
- **SEO**: real `<h1>`, metadata in both locales, hreflang, OG image.
- **No invented claims**: every number is labelled as a sample; the comparison is by category; "live in a day", "first PO in 14 days" and "no consultant" are plan targets, so mark them so or get written approval before shipping.

## 10. Tests and acceptance criteria

Vitest:
- Model: leak is 0.72M when approved at day 36 and 4.32M otherwise; today's-way figures are unseen before day 66.
- Procurement ranking: ok before not-ok; fewer violations first; then lowest total, then fastest.
- Savings: matches the formulas (hours back = requests x (today - with Connect) / 60; labour = hours x 12 x rate; material = monthly spend x 12 x gap %).

Playwright:
- Press play: playback pauses at day 36 with the decision card highlighted; Approve resumes; final leak figure is 0.72M.
- Scrub back below day 36: decision resets.
- Click a floor: pin and floor card appear; toggle MEP and Explode: no console errors.
- Switch to Arabic: `dir="rtl"`, no overflow, clock bar still LTR.
- Reduced motion: no autoplay.
- Keyboard-only run through the hero.

Done means: all of the above passes, both locales and both themes look right at 360, 768, 1280 and 1920 px, and there are zero console errors or hydration warnings.

## 11. Working method

1. Inspect the repo and report: stack, tokens, i18n, test setup, and where the page will live. Ask me anything blocking in **one** batch.
2. Phase 1: tokens, fonts, layout, i18n, `lib/*` with tests.
3. Phase 2: hero room with a flat tower, then the 3D tower, then layers, floor selection and explode.
4. Phase 3: remaining sections.
5. Phase 4: polish, motion, accessibility, performance, tests.

Commit per phase with clear messages. Open one PR per phase, with screenshots in light and dark, English and Arabic. Do not change unrelated files. Do not commit secrets. Keep a short `README` section describing the Site Clock model and how to change the sample numbers.

## 12. Do not

- Do not use gradients, glows, glassmorphism or stock 3D blobs.
- Do not use orange for anything except spend-ahead or leak states (the crane and logo may use it as brand).
- Do not hard-code copy in components; it lives in `content/`.
- Do not name or disparage specific competitor products.
- Do not ship placeholder lorem or fake logos or testimonials.
