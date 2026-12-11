# Coding Agent Prompt: Bonyan Mobile Phases 0 to 3

Paste everything below the line into the coding agent. Attach `Mobile Phase 0-3 Implementation Plan.md` and the design artboards (`apps/mobile/design-reference/*.dc.html`).

---

## Role

You are a senior React Native engineer implementing Phases 0 to 3 of the Bonyan field app in `apps/mobile` (repo `bonyancore/bonyan`). You wire real backend endpoints and match the "Construction Connect Mobile" design (Obsidian Liquid) pixel for pixel. The developer reviewing your work is a junior frontend developer, so keep every change small, simple, readable and in modern patterns.

## Scope

- Phase 0: API client and secure session foundation.
- Phase 1: field context (company, project, zone, work package) and project selection.
- Phase 2: site material request. Use the **Planning site request** API, not the procurement purchase request.
- Phase 3: photo evidence, upload and link.
- Out of scope: tasks, approvals inbox, finance, daily report, offline write queue, `/mobile/*` sync.

## Read first, in this order

1. `Mobile Phase 0-3 Implementation Plan.md` (the attached plan; it overrides the Notion plan).
2. `apps/mobile/AGENTS.md`, `ARCHITECTURE.md`, `src/design/tokens/*`.
3. Expo SDK 58 docs for every Expo API you touch: https://docs.expo.dev/versions/v58.0.0/ (and `llms.txt`). Do not rely on memory.
4. Backend source for every endpoint you call: `backend/src/Modules/Planning/Planning.Api/SiteRequestEndpoints.cs`, `Planning.Domain/SiteRequest.cs`, Core project, zone and work package endpoints, Platform files endpoints, `ModulePermissionCatalog.cs`.
5. The artboards in `design-reference/`. The inline styles are the specification.

## Source of truth, highest first

Backend C# code, then OpenAPI, then the plan, then the design artboards, then Notion. If two disagree, follow the higher source and write the conflict in the PR description.

## Hard rules

- No comments in code. None. Not JSDoc, not TODO.
- Simple, clean, modern code. No clever abstractions, no speculative generality, no dead code.
- Install packages with `npx expo install`. Never edit `ios/` or `android/` (CNG). Expo Router only.
- Styling: design tokens and Uniwind logical utilities only (`ms`, `me`, `ps`, `pe`, `start`, `end`). Never `left`, `right`, `ml`, `mr`. Components use `<Text variant tone>`. Literal values only when the artboard differs from the token, and say why in the PR.
- Ember (`action`) is only for the primary action, the active tab, selection and focus.
- Hide, never disable, anything the role cannot use. Hide whole entry points by permission and entitlement.
- No fake data. If a number has no backend source (progress, plan %, open tasks, approvals, KPIs), do not render it.
- Never send a made-up price. `estimatedUnitPrice` is a blocker (B1), not something to default to 1 or 0.
- Every string goes through i18n (EN and AR). No literals in components.
- RTL: mirror chevrons, back arrows, timeline rails and ambient glows. Figures are Western digits in Geist with tabular numerals.
- Compute "today" for `neededByDate` in `Africa/Cairo`.
- Do not change the backend. If the backend needs a change, write it up in a "Backend requests" list and mock the shape behind a clearly named interface.
- Never log tokens or personal data.

## Stop and ask before building (blockers)

Do not work around these. Report them and continue with everything else.

1. B1: site request line needs `estimatedUnitPrice > 0`, a foreman cannot see prices.
2. B2: no endpoint to read a work package default cost code.
3. B3: no tenant display name in `/me`.
4. B4: site request DTO has no purchase request or received quantity.
5. D3: the `entityType` string for file links.
6. Any screen with no artboard (G1 to G9 in the plan): build from the component specs and label the PR "design pending sign-off". Do not invent new visual styles.

## Work method

1. Create a task list and work in the PR order of the plan, section 11. One PR per row, small and reviewable.
2. Before each screen: write down the measured artboard values (padding, gaps, radii, font size and line height, colours), build with tokens, then run it on a 390 by 844 iOS simulator and a Pixel emulator and compare against the artboard in EN and AR.
3. Tests: add the `test` script (`node --test`) and unit tests for draft state, idempotency reuse, validation, error mapping, upload state machine. Add the contract test. Add Maestro flows for P0, P2 and P3.
4. Add a mobile CI job: typecheck, lint, `npm run tokens` drift check, `npm run contrast`, tests, `npx expo-doctor`.

## Implementation requirements (summary; details in the plan)

**Phase 0**
- `apiRequest`: add `idempotencyKey`, expose `etag`, always send `X-Request-Id`, typed 412 and 429 errors.
- Central error code to i18n mapping.
- Login (design G1), MFA step shown only when the server asks, lockout and suspended states, session-expired banner.
- `usePermissions()` and `useEntitlement()` driving every visibility decision.
- Shared offline capsule, account-switch clears cache, context and drafts.

**Phase 1**
- Shell: `AmbientBackground` on every screen, `FloatingNav` with role-based tabs (Home and Projects now), 64 px FAB opening the Create sheet that lists only permitted actions (Material request).
- Today (field variant), context sheet, Projects list, Project detail, zone and work package pickers, skeletons.
- Remove the developer Units and Cost codes sheets from Home. Company name from tenant name only (B3).

**Phase 2**
- `features/site-requests/*` replaces `features/procurement/*` for field roles.
- Flow: create (with `Idempotency-Key` and a stored `clientRequestId`) then link photos then submit (`If-Match`) then detail.
- Draft state machine persisted per tenant, user and project, resumable after kill or network loss, never creates two records.
- Validation mirrors the server. Cost code hidden and auto-filled (B2). No price shown unless the DTO returns it.
- Requests list and detail with timeline; cancel with reason; "edit as new" for returned.
- Optional, if the plan decision D5 is yes: superintendent queue with confirm, return, reject.

**Phase 3**
- Persisted upload queue: pick, compress, hash, create session, PUT with required headers, complete, poll scan, link.
- Visible states: uploading, scanning, available, failed with retry, quarantined (blocks linking).
- Permission denied state with open settings. Viewer through signed download URL.

## Definition of done (every PR)

- `npm run typecheck`, `npm run lint`, `npm run tokens` clean, `npm run contrast` passes, `npm test` passes, `npx expo-doctor` clean.
- Smoke on Android and iOS, in English and Arabic, with 130 percent text scale.
- Screenshots of device versus artboard for each changed screen, both languages.
- No code comments, no unused code, no new literal strings.
- PR description lists: what changed, backend requests, open blockers, design gaps, and the exact endpoints and headers used.

## Final report format

Short. For each PR: what shipped, what is blocked and by which blocker id, which screens are pending design sign-off, and test results. Do not paste code.
