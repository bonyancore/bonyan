# Bonyan Mobile — Phase 0 to 3 Implementation Plan

Scope: secure session (P0), field context (P1), the site material request (P2), photo evidence (P3).
Repo: `bonyancore/bonyan/apps/mobile`. Audited at `main` = `3e77a6c` (Dec 2026). The Notion plan MOB-IMP-01 was audited at `4d7721a`; this plan supersedes its backend-gap table.
Design source of truth: **Construction Connect Mobile** canvas, "Obsidian Liquid" (dark, glass, Ember `#F0A04B`).

Evidence labels used below: **[V]** verified in code or contract, **[D]** read from a design artboard, **[?]** not verifiable from what I could read; the agent must check before building on it.

---

## 0. Read this first: six corrections to the Notion plan

These change what gets built. Each was verified in the backend source.

| # | Finding | Impact |
| --- | --- | --- |
| C1 | `procurement.purchase_request.create` is granted only to `tenant_admin` and `procurement_officer`. Foreman and superintendent hold only `purchase_request.view` and `planning.site_request.create`. [V `ModulePermissionCatalog.cs`] | The current mobile form (`requests/new.tsx` → `POST /procurement/purchase-requests`) returns 403 for the people it is built for. **Phase 2 must use the Planning site request**, not the purchase request. The confirmed site request creates the purchase request on the server (`SiteRequestConfirmedConsumer`). |
| C2 | A site request line requires `estimatedUnitPrice` **greater than 0** (`ValidStoredAmount`: `> 0`, 4 decimals). The foreman has no `procurement.price.view`, so the API hides the price from them. [V `SiteRequest.cs`] | The current code sends `estimatedUnitPrice: 0`, which is rejected with `planning.site_request_line_invalid`. A foreman cannot satisfy the contract today. **Blocker B1.** |
| C3 | Every line requires a postable `costCodeId`. A work package has a cost-code mapping with a default (`PUT /core/work-packages/{id}/cost-codes`, `defaultCostCodeId`), but I found no read endpoint for it. [V PUT only; ? GET] | A foreman does not know cost codes. The form must auto-fill the work package default and hide the field. **Blocker B2.** |
| C4 | Site request create requires `Idempotency-Key` and carries a `clientRequestId`. Submit, confirm, return, reject and cancel require `If-Match` (row version). The mobile client sends no `Idempotency-Key` anywhere. [V `SiteRequestEndpoints.cs`, grep] | Add idempotency and ETag handling to the client before any write ships. Duplicate `clientRequestId` returns 409 `planning.site_request_duplicate`. |
| C5 | Backend now exposes the endpoints Notion listed as missing: `GET /core/projects` (keyset), `GET /core/work-packages`, `GET /core/trades`, `GET/POST /planning/site-requests`, `/queue`, `/{id}`, `/submit`, `/cancel`. [V OpenAPI + code] | Phase 1 and the requester feed are unblocked. Still missing: tenant display name, WP default cost code read, approval inbox (Phase 4), push registration. |
| C6 | The mobile app is already about 60 to 70 percent built for P0 to P3: SecureStore tokens, single-flight refresh, route gate with redirect restore, tenant-scoped query keys, context store, zone and work package pickers, upload manager. [V] | The job is **align, replace and polish**, not greenfield. The largest visual gaps are listed in section 3. |

Also: the committed OpenAPI snapshot has no response schemas (`content?: never`), and it lacks the goods receipt, RFQ, PO and invoice endpoints that exist in code. Response types in `contracts.ts` are hand-written. Treat backend C# DTOs as the source of truth until the snapshot is regenerated with typed responses.

---

## 1. Sources of truth and precedence

1. Backend C# DTOs and endpoint code (what actually runs).
2. `contracts/openapi/v1.json` for paths and request bodies, when it agrees with the code.
3. This plan.
4. Design artboards for visuals (section 4).
5. Notion MOB-IMP-01 for product intent only.

If two sources disagree, stop, note it in the PR, and follow the higher one.

### Design language decision

Two visual systems exist in the workspace:

- **Obsidian Liquid** (dark, glass, Ember, Geist and IBM Plex Sans Arabic): the Construction Connect Mobile canvas. The repo's tokens match it exactly [V: background `#090C10`, surface `#10161D`, raised `#1F2833`, action `#F0A04B`, radii 10/14/16/20/32, springs identical].
- **Site Ledger / Calm** (light, navy and hi-vis yellow, IBM Plex): the web design system. It also holds three Arabic mobile boards (`Mobile-Request`, `Mobile-SkelToday`, `Mobile-SkelList`).

**Decision applied here: mobile stays Obsidian Liquid.** The Calm mobile boards are used only for information architecture and behaviour (trade pills, quantity steppers, "saved on this device" chip, draft plus send footer, skeleton shapes), restyled with Obsidian tokens. The project's own open question #10 asks for this to be confirmed; please confirm before the agent starts (D6).

---

## 2. Backend contract reality (phases 0 to 3)

### 2.1 Auth and session (P0)

| Operation | Notes |
| --- | --- |
| `POST /platform/auth/login` (`LoginRequest`: email, password, optional MFA code) | Errors mapped today: `platform.invalid_credentials`, `platform.account_locked` (423), `platform.tenant_suspended` (403). |
| `POST /platform/auth/refresh`, `POST /platform/auth/logout`, `GET /platform/auth/me` | `me` returns id, tenantId, names, jobTitle, locale, numerals, calendarPref, timeZone, mfaEnabled, roles, permissions. No tenant display name [? verify]. |
| `GET /platform/me/permissions?projectId=` | Project-scoped permission set. Drives "hide, never disable". |
| `GET /platform/entitlements/me` | Module on/off. A tenant may not have Planning; hide the request flow then. |

### 2.2 Context (P1)

| Operation | Notes |
| --- | --- |
| `GET /core/projects?status&projectType&q&cursor&limit` | Keyset. `ProjectSummary`: id, code, nameAr, nameEn, status, projectType, contractCurrency, plannedStartDate, plannedEndDate. **No progress, plan %, task or approval counts.** |
| `GET /core/projects/{id}`, `GET /core/projects/{id}/zones` | Zone tree via `parentId`, `path`, `depth`. |
| `GET /core/work-packages?projectId&status&tradeId&cursor&limit` | `WorkPackageSummary`: id, projectId, tradeId, zoneId, parentId, code, nameAr, nameEn, status, progressMethod. Site requests accept only `planned` or `active`. |
| `GET /core/trades` | Group work packages by trade (the design's "Trades" list). |
| `GET /core/units`, `GET /core/cost-codes`, `/tree` | Units are needed for the quantity unit. Cost codes only as a fallback. |

### 2.3 Site request (P2)

Header (`CreateSiteRequestInput`): `projectId`, `workPackageId` (both required), `activityId?`, `zoneId?`, `clientRequestId` (uuid, required), `neededByDate` (`>=` today in `Africa/Cairo`, else `planning.needed_by_in_past`), `requestType` (`material` | `equipment` | `labour`), `priority` (`normal` | `urgent`), `currency` (3 capitals), `lines` (1 to 100), `notes?` (max 4000).

Line: `costCodeId` (postable), `materialId?` or `itemDescription` (min 3 characters when no material), `quantity` (`> 0`, max 4 decimals), `unitCode` (max 32), `neededByDate` (`>=` header), `estimatedUnitPrice` (`> 0`).

| Operation | Header and rule |
| --- | --- |
| `POST /planning/site-requests` | `Idempotency-Key` required. Creates status `draft`. Needs `planning.site_request.create`. |
| `POST /planning/site-requests/{id}/submit` | `If-Match` required. `draft` or `returned` → `submitted`. Only the requester. |
| `GET /planning/site-requests?projectId=` | Own requests only for roles without `view_all`. Max 100, newest first, **no cursor**. |
| `GET /planning/site-requests/{id}` | Returns `ETag`. Not visible to other foremen. |
| `POST /planning/site-requests/{id}/cancel` | `If-Match`, `reason` required (max 4000). Requester only, from `draft`, `submitted`, `returned`. |
| `confirm`, `return`, `reject`, `queue` | Superintendent and PM (`planning.site_request.confirm`). Cannot act on own request (`planning.site_request_self_confirm`). Out of P0 to P3 for foremen; build only if D5 says so. |

States: `draft → submitted → confirmed | returned | rejected`, `cancelled`. `returned` can be re-submitted but **there is no edit endpoint**, so a returned request is corrected by cancel and a new request (pre-filled). Confirmed requests are frozen; the quantity or date may have been changed by the confirmer (`changes`, not yet in `SiteRequestDto` [?]).

Role grants [V]: create = tenant_admin, project_manager, superintendent, foreman. view = those plus procurement_officer. view_all = no foreman. price.view = no foreman, no superintendent.

Error codes to map to localized messages (Arabic and English text already exist server-side in `PlanningErrorCodes`):
`planning.site_request_invalid`, `_currency_invalid`, `_no_lines`, `_line_invalid`, `_wrong_state`, `_self_confirm`, `_all_lines_rejected`, `_duplicate`, `_not_found`, `planning.needed_by_in_past`, `planning.reason_required`, `planning.activity_reference_invalid`, `concurrency.precondition_failed` (412), `platform.module_read_only`, `platform.module_not_enabled`, `platform.forbidden`.

### 2.4 Files (P3)

`POST /platform/files/uploads` → `{ fileId, uploadSessionId, uploadUrl, expiresAt, requiredHeaders }` → direct `PUT` of bytes to `uploadUrl` with `requiredHeaders` (not through `apiRequest`) → `POST /platform/files/{id}/complete` → poll `GET /platform/files/{id}` until available (states: pending_upload, scanning, available, quarantined) → `POST /platform/files/{id}/links` `{ entityType, entityId, linkRole, caption }`. Request fields: contentType, sizeBytes, category, originalName, sha256, clientRef, projectId, entityType, entityId, visibility.
`entityType` is free text on the server [V: only "required" validation found]; agree the value with backend (`site_request` recommended) before building. Limits and allowed types come from the server; the backend-alignment doc cites 25 MB and JPEG, PNG, HEIC, WebP [? verify against the real validator].

### 2.5 Blockers and gaps (need a backend or product owner)

| ID | Gap | Recommended resolution |
| --- | --- | --- |
| B1 | `estimatedUnitPrice > 0` required but foreman cannot see prices | Backend: make it optional for site roles and derive from the material price book; project rule is "the system gathers prices, the officer only approves". Until then the foreman form cannot submit. Do **not** send a fake non-zero price. |
| B2 | No read of the work package default cost code | Backend: `GET /core/work-packages/{id}/cost-codes` (default plus allowed), or default server-side when `costCodeId` is null. |
| B3 | No tenant display name or logo | Add `tenantName` to `/me` or entitlements. Needed for the context chip ("Delta Build"). Today the code wrongly uses `jobTitle`. |
| B4 | `SiteRequestDto` has no link to the purchase request or received quantity | Add `prStatus`, `purchaseRequestId`, `quantityReceived` per line for the "ordered / delivered" display promised in the backend-alignment doc. Until then the timeline stops at "Confirmed". |
| B5 | OpenAPI snapshot is stale and untyped | Regenerate `v1.json` and `v1.d.ts`; add `Produces<T>` so responses are typed. Remove `PendingBackendPaths` from `contracts.ts` afterwards. |
| B6 | No edit for `returned` requests | Product: accept "cancel and recreate", or add `PATCH`. |
| B7 | Zone filter on work packages | `WorkPackageSummary.zoneId` exists, but confirm that `GET work-packages` lets the client narrow by zone; otherwise filter client-side. |

---

## 3. Current mobile state (audit of `apps/mobile` at `3e77a6c`)

### Built and sound (keep)
- `core/auth/token-storage.ts`: `expo-secure-store`, `WHEN_UNLOCKED_THIS_DEVICE_ONLY`, in-memory on web.
- `core/auth/session-store.ts`: bootstrap, offline-safe cold start (tokens kept on `NetworkError`), login clears tenant cache first, logout always clears local state.
- `core/api/client.ts`: Problem Details, ETag and If-Match, timeout, single-flight refresh.
- `core/api/config.ts`: fails fast without `EXPO_PUBLIC_API_URL` outside dev, rejects localhost in production.
- `core/query/keys.ts`: every key carries tenant and user. `online.ts` wires `onlineManager` to `expo-network`.
- `app/_layout.tsx` route gate with pending-redirect restore. `features/context/*`, `features/files/*`, upload manager with tests.

### Defects and gaps to fix

| ID | Location | Problem | Fix |
| --- | --- | --- | --- |
| M1 | `features/procurement/*`, `requests/new.tsx`, `requests/[id].tsx` | Wrong endpoint (PR) for field roles; price hard-coded 0 | Replace with `features/site-requests/*` on the Planning API (section 6.3). Keep procurement PR code only if D5 enables a procurement-officer form. |
| M2 | `core/api/client.ts` | No `Idempotency-Key` | Add `idempotencyKey` option; send header; reuse the key across retries of one logical submit. |
| M3 | `core/api/contracts.ts` | Response DTOs hand-written, drift risk | Add a contract test (section 9) that fails when a field the app reads disappears from the backend DTO list. |
| M4 | `(tabs)/index.tsx` | Home exposes developer sheets (Units, Cost codes) not in the design | Remove from Home. Move reference data into the form fields that need it. |
| M5 | `(tabs)/_layout.tsx` | Tabs are Home, Projects, Settings and there is no FAB or Create sheet; artboards show Home, Projects, Tasks, Approvals plus a 64 px FAB | Rebuild the shell (section 5.1). Settings moves into the context sheet profile row (D4). |
| M6 | Screens | The two ambient glows from the artboards are not used (`ambient` tokens are unused in any screen) | Add an `AmbientBackground` used by every screen (section 5.1). |
| M7 | `(tabs)/index.tsx` | Company chip uses `user.jobTitle` as company name | Use tenant name (B3); fall back to "Workspace" without inventing a name. |
| M8 | `(tabs)/projects.tsx` | Filter label is a hard-coded Arabic string chosen by comparing an English translation | Use i18n keys. Audit all screens for literal strings. |
| M9 | `(auth)/login.tsx` | Generic form, no artboard | Needs a design (G1). |
| M10 | Tab bar active pill | Border uses `colors.lineFocus` (0.16); artboard is `rgba(255,255,255,0.12)` | Fix during the pixel pass. Expect more deltas of this size. |
| M11 | `package.json` | Tests use `node:test` but no `test` script; `.github/workflows/ci.yml` has no mobile job | Add `test`, and a mobile CI job: typecheck, lint, tokens check, contrast, tests, `expo-doctor`. |
| M12 | Settings screen | Shows raw `tenantId` and API URL | Dev-only (`__DEV__`); production shows name, role chips, language, sign out. |
| M13 | `ARCHITECTURE.md` | Mentions `IMPLEMENTATION_BRIEF.md` that is not in the repo | Add the brief (it exists in the project docs) or fix the reference. |

---

## 4. Design specification (Obsidian Liquid)

Normative reference: the `.dc.html` artboards (inline styles are the spec). Provide them to the agent under `apps/mobile/design-reference/` (a bundle is delivered with this plan). Screenshots are exports from the same files.

### 4.1 Tokens
Already in `src/design/tokens/*`. Key values [D Foundations]: type scale display 34/40, title1 28/34, title2 22/28, headline 17/24, body 15/22, callout 14/20, footnote 13/18, caption 12/16, overline 11/14 mono caps, KPI 32/36. Arabic adds 4 px line height, zero tracking, no caps. Figures stay Western digits in Geist with tabular numerals. Spacing 4/8/12/16/20/24/32/48. Radius chip 10, field 14, solid 16, card 20, sheet 32. Touch target 48, field and button 52, tab bar 64, FAB 64, gutter 20, tab bar offset safe area + 12, list bottom padding 120. Motion: press spring (22/320/0.8) scale 0.97, sheet spring (28/260/1) snaps 50 and 92 percent, durations 120/220/360, skeleton sweep 1200 ms, reduced motion turns springs into 120 ms fades.

### 4.2 Shared anatomy (all screens, 390 × 844 artboard)
- Background `#090C10` plus two glows: top-end circle 420 px at (end −120, top −120) `radial-gradient(closest-side, rgba(132,182,235,0.20–0.22), transparent)`; start-side circle 380 px at (start −140, top 330–360) `rgba(240,160,75,0.12–0.14)`. Glows mirror in RTL.
- Content: padding 20 top and sides, vertical gap 16, list bottom padding 120.
- Glass control (back, bell, search, chip): fill `rgba(26,34,44,0.58)`, blur 28 saturate 160, border `rgba(255,255,255,0.10)`, inset highlight `0 1px 0 rgba(255,255,255,0.18)`.
- Card: gradient `#1A222C → #141B23`, border `rgba(255,255,255,0.07)`, inset `0 1px 0 rgba(255,255,255,0.06)`, shadow `0 8px 24px rgba(0,0,0,0.30)`, radius 20, padding 16.
- Solid list card: `#10161D`, border `rgba(255,255,255,0.08)`, radius 20, rows min-height 64, padding 10/14, 1 px divider `rgba(255,255,255,0.06)`, icon tile 36 radius 12 with status tint, title 15/20 500, subtitle 12/16 `#AEB6C1`, chevron 18 (mirrors in RTL).
- Section header: title 17/24 600, optional end link 13/500 Ember with 24 min height.
- Status badge: height 28, padding 0 10, radius 10, 12/500, tint 14 percent; always an icon plus label (never colour alone).
- App bar (inner screens): back 44 glass circle, title 17/22 600 ellipsis, subtitle 12/16 `#AEB6C1`, trailing 44 glass circle.
- Floating nav: bar 64 high, radius 32, glass material with `0 16px 40px rgba(0,0,0,0.45)`, padding 0 8, space-between. Active item: 48 high pill, padding 0 12, radius 24, fill `rgba(255,255,255,0.10)`, border `rgba(255,255,255,0.12)`, Ember icon (22, stroke 1.8–2.2) plus label 13/600. Inactive: 48 × 48, icon 22 `#AEB6C1`. Count badge: min 18, radius 9, Ember fill, `#1B1206` text 11/600, 2 px border `#1A222C`, at top 3 / end 2. FAB: 64, gradient `#F6B05C → #EC9A3F`, inset `0 1px 0 rgba(255,255,255,0.4)`, shadow `0 12px 28px rgba(240,160,75,0.30)`, plus icon 26 stroke 2.2; 12 gap from the bar.
- Sheet: scrim `rgba(0,0,0,0.55)`; surface `rgba(18,24,32,0.88)`, blur 40 saturate 150, radius 32 top, border `rgba(255,255,255,0.10)`, inset `0 1px 0 rgba(255,255,255,0.14)`, shadow `0 -16px 48px rgba(0,0,0,0.5)`, padding 10/20/28, grabber 40 × 5 `rgba(255,255,255,0.22)`, header title 17/600 plus 44 close circle `rgba(255,255,255,0.06)`.

### 4.3 Screens that exist in the canvas (build to the artboard)
1. **Today** (`Today`, `TodayAr`): chip (44, radius 22) with 32 avatar gradient `DB`, company, "/", project (max 96, ellipsis), chevron 16; bell 44 with 9 px coral dot (border 2) at top 10, end 11; date 13/18 `#8A95A3`; greeting 28/34 600 (Arabic 28/38); segment Company | Project | Mine (track `#0C1117` radius 16 padding 4, border `rgba(255,255,255,0.06)`; items 36 high radius 12; active `#1F2833` with 0.12 border and 600 text); KPI cards (flex 1.15 and 1); alerts card (coral tint `rgba(242,122,109,0.07)`, border `0.28`); "Waiting on you" solid list.
2. **Create sheet** (`Capture`, height 500, detents 40/70/100): rows 56 high radius 16 fill `rgba(255,255,255,0.05)`, padding 0 14, gap 12, icon 20 Ember, text 15; footnote 12/18 `#8A95A3` "Only actions your role can use are listed." Entries: Daily report, **Material request**, Snag or issue, Photo update, Delivery received.
3. **Context switcher** (`Switcher`, height 560): overline "COMPANY" (mono 11/14, tracking 0.08em, caps `#8A95A3`), company row 56 high radius 14 fill `rgba(240,160,75,0.12)` with 36 avatar, name 14/500, role 12 `#AEB6C1`, check; overline "PROJECT"; rows 56 high radius 14, padding 0 12, 8 px status dot (honey `#F4D167`, mint `#5ED1A1`, coral `#F27A6D`, muted `#8A95A3` for "All projects"), name 14/500, trailing 12 tabular value, selected row Ember tint plus check.
4. **Projects** (`Projects`): back, title "Projects" with "3 active" caption, search circle; search capsule 48 high radius 24 glass with 15 px placeholder; `ProjectCard` (name 17/24 600, location 12, badge top end, Progress row with `58% · plan 64%`, 8 px bar with plan marker 2 × 16, counts row).
5. **Project detail** (`ProjectDetail`): status card with badge and handover date, 32/36 progress figure, bar; three stat cards (22/28); "Trades" solid list (icon tile 36 tinted, name 15, `74% · Karim`).

### 4.4 Screens missing from the canvas (design gaps)
The agent must not invent these. Build them only from the component specs in `ComponentsA/B` and mark each PR "design pending sign-off". Recommended: add them to the canvas first (I can draft them).

| ID | Screen | Spec source |
| --- | --- | --- |
| G1 | Login (email, password, optional MFA, session expired banner, offline) | Calm `Form-Login` for fields and copy; Obsidian styling. |
| G2 | **Material request form** | `Mobile-Request` IA (trade pills, line rows with −/+ steppers 44, needed-by pills, note, "saved on this device" chip, footer Draft + Send) restyled; `TextField` 52 high, `SelectField` opens a bottom sheet with search above 8 items, `DatePicker` shortcuts Today, Tomorrow, Next week then calendar sheet, `FormSection` with primary button pinned above keyboard. |
| G3 | Request detail with status timeline | `TimelineItem` (current step is the only Ember element; rail flips in RTL), `StatusBadge`. |
| G4 | Photo evidence strip and states (queued, uploading with progress, scanning, available, failed with retry, quarantined) | `ProgressBar`, `Toast`/`Snackbar`, glass capsules. |
| G5 | Zone and work package picker sheets | `SelectField` sheet pattern; zone tree indentation. |
| G6 | Today for foreman ("My day on site") | The canvas draws only the owner and PM variant (cash, overruns). |
| G7 | Profile and settings | None drawn. |
| G8 | No-access state (Foundations: "deep link to something the user cannot open lands on a plain No access state") | `EmptyState`. |
| G9 | Arabic version of every screen except Today | RTL rules in `ARCHITECTURE.md`. |

---

## 5. Phase 0: API and secure session foundation

Most of this is built. Remaining work:

**Goal:** a real device can sign in, survive a restart, refresh safely, sign out, and never show protected screens or another company's data.

Tasks
1. `client.ts`: add `idempotencyKey` and send `Idempotency-Key`; expose `etag` from every response; add `X-Request-Id` correlation id (already `requestId` option; always set it); map `412` to a typed `PreconditionFailedError`; map `429` with `Retry-After`; map `platform.module_read_only` and `platform.module_not_enabled`.
2. Typed error layer: `core/api/errors.ts` converts `ApiError.code` to an i18n key (`errors.<code>`) with an Arabic and English string; screens never print `error.message` from the server except as a fallback.
3. Login hardening: MFA field shown after a server MFA-required response (not as a permanent link); lockout and suspended-tenant states; rate-limit message; show/hide password; keep the session-expired banner. Apply design G1.
4. `useOnlineStatus` already reads `expo-network`; add the honey offline capsule beneath the app bar (component `OfflineState` exists) to every screen shell instead of per screen.
5. Refresh failure paths: test 401 during a request, refresh success replays the request once, refresh failure expires the session with `session_expired`, network failure during refresh does not log out.
6. Account switch: login with a different user clears Query cache, context store, drafts and upload queue (verify `reconcileWithSession` is called for context and drafts on `notifyListeners(null)`).
7. Environments: `EXPO_PUBLIC_API_URL` per profile in `eas.json` (dev, staging, production). No fallback in production [done in config].
8. Permissions and entitlements: a `usePermissions()` hook (`has('planning.site_request.create')`, project-scoped) and `useEntitlement('planning')`, backing every "hide, never disable" decision.
9. Add the missing CI job and `test` script (M11).

Acceptance: Maestro flow on a real Android device (and iOS where available): cold login, kill app, relaunch (still signed in), airplane mode on cold start (retry screen, tokens kept), token expiry mid-session (silent refresh), forced refresh failure (login screen with banner), logout (tokens gone), login as another user (no stale data).

---

## 6. Phase 1: Field context and project selection

**Goal:** the app always knows company, project, zone and work package, and only offers authorized choices.

### 6.1 Shell (applies to all phases)
- Route groups: `(auth)` and `(app)`; inside `(app)`: `(tabs)` plus stack screens `projects/[id]`, `requests/new`, `requests/[id]`. Create sheet is a route-driven modal (`create`), not a tab.
- `FloatingNav` replaces `FieldTabBar`. Tab list comes from a role config (Foundations table). Phase 0 to 3 ships Home and Projects only; Tasks, Approvals, Inbox appear when their phases land (hidden, never disabled). The count badge slot is wired but empty.
- `AmbientBackground` component (two glows from section 4.2) wraps every screen.
- FAB visible whenever the role has at least one Create action; the Create sheet lists only enabled entries. In P0 to P3 that is **Material request** (needs `planning.site_request.create` and the planning entitlement).
- Bell: render only when the Notification inbox exists (Phase 4). Do not ship a dead button (D4).

### 6.2 Screens and data
| Screen | Data | Notes |
| --- | --- | --- |
| Today (G6 variant) | `me`, selected project, `GET site-requests?projectId` (own) | Greeting, date, context chip, segment (Company hidden without cross-project scope; Project; Mine = my requests), "My requests" solid list (status badge, number, item, needed-by), empty state with "New request" action. **No KPI or cash cards for field roles; no fake numbers.** |
| Context sheet (`Switcher`) | `GET /core/projects` (paged, search), `me` | Company row (name from B3, role chips), project rows with status dot and code, search above 8, "All projects" only when the role can aggregate. Selecting a project clears zone and work package. Profile row opens Settings (D4). |
| Projects list | `useProjectsQuery` | Search capsule, status filter chips (All, Active, Setup), `ProjectCard` with name, `code · location`, status badge. **Omit progress, plan, tasks, approvals until their sources exist**; do not render zero or placeholders. Pull to refresh, load more on end reached. |
| Project detail | `projects/{id}`, zones, work packages, trades | Status card (badge, planned end date, no progress ring), stat cards limited to real counts (zones, work packages), "Trades" list = work packages grouped by trade with status badge, tap to select as the active work package. |
| Zone picker sheet | zones tree | Indented tree with search, recents (max 5, existing store), archived hidden. |
| Work package picker sheet | work packages for project (+ zone if B7) | Code, name, status; only `planned` and `active` selectable. |

### 6.3 Tasks (file level)
- `features/context/*`: keep; add `selectedTradeId` filter; add `usePermissions` revalidation on login and on `accessNotice`.
- Delete developer catalog sheets from Home; keep `UnitsSheet` and cost-code selector only as fallback pickers inside the request form.
- `features/context/queries.ts`: `useValidatedFieldContext` stays the single source for "what may I act on"; add `isEmpty` states (no projects, no work packages, no permission).
- Replace `getStatusBadgeSpec` mapping with the three artboard variants (mint / honey / coral) plus neutral, always icon plus label. Map backend statuses: project (`setup`, `active`, `on_hold`, `closing`, `closed`, `cancelled`), work package (`planned`, `active`, `on_hold`, `completed`, `archived`).
- Persist last project and zone in the existing store; revalidate against `GET projects` after login; show the `project_access_revoked` notice (exists) using the Dialog or Toast spec.
- Skeletons matching final layout for Today, Projects and Project detail (shape from `Mobile-SkelToday` and `Mobile-SkelList`), 1200 ms sweep, static under reduced motion.

Acceptance: fresh install shows empty state without demo data; selecting a project scopes every query (verified by key inspection); logging in as another user shows none of the previous selection; losing access to a project (remove membership server side, refresh) resets context with a notice; all lists page by cursor.

---

## 7. Phase 2: Site material request

**Goal:** a foreman submits a valid request in under 30 seconds after context is chosen, once, safely, and sees its status.

Blocked on B1 and B2 for real submission. UI, validation, drafts and tests can be built now against a mock.

### 7.1 Flow
1. FAB → Create sheet → Material request (or "New request" from Today). Context must be set (project required; zone and work package preselected from context, editable).
2. Form (G2), one screen, no wizard:
   - Work package (preselected; sheet).
   - Zone (optional; sheet).
   - Items: one or more line rows. Each row: item (free text min 3 characters, or material pick if a material endpoint is available [? `GET /core/materials`, `POST /core/materials/match` exist; evaluate]), quantity (stepper plus keypad, 4 decimals max), unit (default from material or work package default unit), cost code **hidden and auto-filled** (B2).
   - Needed by (Today, Tomorrow, Next week, calendar; never before today in Cairo time; line date never before header date).
   - Priority (Normal | Urgent). Request type fixed to `material` in this release.
   - Note (max 4000).
   - Photos (Phase 3 component, optional).
   - Footer: Save draft | Send.
3. Review dialog (existing `Dialog` spec): item summary, count of lines, needed-by, photo count. Primary "Send".
4. Submit: create (idempotent) → upload and link photos → submit (If-Match) → navigate to detail with a success toast (check draws in 360 ms, success haptic).

### 7.2 Data and state
- `features/site-requests/api.ts`: `createSiteRequest`, `submitSiteRequest(id, etag)`, `cancelSiteRequest(id, etag, reason)`, `listSiteRequests(projectId)`, `getSiteRequest(id)`.
- `features/site-requests/model.ts`: DTO types mirrored from C#; `mapProblemCode`; status helpers.
- `features/site-requests/draft-store.ts` (replace `procurement/draft-store.ts`): per user, tenant and project; fields above; `clientRequestId` generated **once per draft** (UUID v7 via `expo-crypto`), `idempotencyKey` persisted with it, `createdRequestId` and `etag` persisted after the create succeeds, `phase: 'editing' | 'created' | 'submitted'`. Retry after a network failure resumes from the stored phase and never creates a second request. Drafts are cleared on sign-out and account switch.
- Query keys: `siteRequests.list(tenant, user, projectId)` and `detail`. Invalidate after create, submit, cancel.
- Offline: **no offline write queue** until the backend idempotency contract is agreed. Offline shows the draft chip "Saved on this device" and disables Send with an inline reason (the artboard pattern is Draft + Send). Do not silently queue.

### 7.3 Validation (client mirrors server)
Required: work package, at least one line, item (3+ characters or material), quantity > 0 and ≤ 4 decimals, unit, needed-by ≥ today (Cairo), line date ≥ header date, notes ≤ 4000. Inline errors with icon and text under the field, focus the first invalid field, shake once (8 px) and error haptic. Short-notice warning is a server concern (not blocking); show server warnings if the response carries them [?].

### 7.4 Requester feed and detail
- Today "My requests" and a Requests list (from Today "See all"): status badge, `PLN_SR` number, first item plus "+N", needed-by, newest first, pull to refresh. Empty state with action.
- Detail (G3): header number and status, summary card, lines list (no price for roles without `price.view`; render price only when the DTO returns it), photos strip, `TimelineItem` rail: Requested → (Confirmed | Returned | Rejected | Cancelled) → Purchase request → Ordered → Delivered (last three appear only when B4 supplies data; never invented). Returned and rejected show the reviewer's `decisionNote` in a coral-tint card. Actions by state: Cancel (requester, confirm dialog with reason field), "Edit as new" for returned (pre-fills a new draft; B6).
- Concurrency: send `If-Match`; on 412 reload and show the conflict Snackbar with Retry.

### 7.5 Superintendent queue (optional, decide in D5)
`GET site-requests/queue?projectId` plus confirm (per-line quantity and date adjustments, `overBudgetAcknowledged`), return and reject (reason required). This is the natural second half of the loop and the PR creator, so I recommend including it in Phase 2 behind `planning.site_request.confirm`.

Acceptance: one server record per submit regardless of double taps, retries or app kill mid-submit (test each); no price field or value shown to a foreman; Arabic user completes the form with Western digits in under 30 seconds (timed on a mid-range Android); every field has loading, empty, error, and offline states.

---

## 8. Phase 3: Photo evidence

**Goal:** photos reach object storage, are scanned, and link to the exact request without orphans or duplicates.

Existing: `features/files/upload-manager.ts`, `media.ts`, `PhotoEvidencePicker.tsx`, with tests. Work:

1. Entity linking target changes from `purchase_request` to the site request (`entityType` value agreed with backend, D3). Link happens after the request exists (post-create, pre-submit) and before submit; a submit that fails after linking keeps links (idempotent: link again is a no-op via the stored `linked` flag; if the server returns a duplicate link error, treat as success).
2. Pipeline per photo, persisted in a queue store (survives restarts): `picked → compressed → hashed → session → uploading → completing → scanning → available → linked`; failures at any step expose Retry and Remove. Cancel aborts the in-flight `PUT`.
3. Camera and gallery through `expo-image-picker`; compress and resize with `expo-image-manipulator` (long edge 1600, quality about 0.8); SHA-256 with `expo-crypto`; keep EXIF time and GPS when the user allows location. Do not invent size or count limits: read them from the server rejection codes and show the message. Visible permission-denied state with a "Open settings" action.
4. `PUT` uses `requiredHeaders` exactly, not `apiRequest`, with progress via `expo-file-system` upload task; expired URL (`expiresAt`) triggers a new session once.
5. Poll file metadata with backoff while `scanning`; `quarantined` shows a danger state and blocks linking; the Send button waits for available files or lets the user remove them (explicit choice, no silent drop).
6. UI (G4): horizontal strip of 72 px thumbnails radius 14 with state overlay (progress ring, scan shimmer, check, retry, remove), "Add photo" tile 72 with camera icon, count caption "2 of N" only if the server defines a max, thumbnails in the detail screen open a viewer using `POST /files/{id}/download` (signed URL, never cached beyond the viewing session).
7. Orphans: a file created but never linked is cleaned by the server; the client still drops it from its queue on user removal and sign-out.

Acceptance: airplane mode during upload, then reconnect, resumes or restarts cleanly; killing the app mid-upload recovers on next launch; a quarantined file never links; a request with photos shows the same photos on its detail; no duplicate links after retries.

---

## 9. Cross-cutting requirements

- **i18n**: add keys for every string above in `locales/en.ts` and `locales/ar.ts`; no literals in components (M8). Server messages are a fallback only. Dates via `Intl` with the user's calendar preference; digits Western.
- **RTL**: logical utilities only; mirror chevrons and back arrows; timeline rail and ambient glows flip; `Today` greeting line height boost for Arabic. Test every screen in both languages and with 130 percent font scale.
- **Accessibility**: 48 px targets, labels on icon buttons, status never by colour alone, announce toasts politely, reduced motion path, contrast script (`npm run contrast`) green.
- **Security**: no tokens or PII in logs; screens that can show cost fields are not in this release; deep links to inaccessible records land on the No-access state (G8).
- **Performance**: lists use `FlatList` tuned or FlashList (decide D7), memoized rows, images through `expo-image`, no blur on Android (solid fallback exists), startup under budget measured on a low-end Android.
- **Code rules (project standard)**: simple, clean, modern patterns; **no comments in code**; follow `AGENTS.md`: check Expo SDK 58 docs before touching Expo APIs, install packages with `npx expo install`, run lint and typecheck before declaring done.

### Tests
- Unit (`node:test`, existing runner): draft state machine, idempotency reuse, validation, error mapping, status mapping, query-key isolation, upload state machine, cursor paging.
- Contract test: a fixture of the C# DTO property names for the endpoints used; fails if the hand-typed `contracts.ts` references a missing field.
- Component or screen: render states (loading, empty, error, offline) per screen in EN and AR.
- Maestro device flows (new): P0 session flow; P1 select context; P2 create request offline-then-online with double tap; P3 photo attach with interruption.

---

## 10. Pixel-perfect protocol

1. Per screen, open the artboard source and the screenshot; write the measured spec as a comment-free test fixture or a short `SPEC.md` table (padding, gaps, radii, font size and line height, colours) next to the screen.
2. Build with tokens first; use literal values only when the artboard differs from the token and record why.
3. Run the app on a 390 × 844 simulator (iPhone 15) and a Pixel 7 emulator; capture screenshots at 3x and compare against the artboard export with an image diff (tolerance: text anti-aliasing only). Attach both and the diff to the PR.
4. Verify Arabic (`TodayAr` is the only Arabic artboard) and mirror other screens by rule; call out any assumption.
5. Known limits: blur is iOS only (Android uses the solid fallback); artboard fonts are Geist and IBM Plex Sans Arabic, already bundled.
6. A screen is "done" when the diff review is signed off by a designer, not by the developer.

---

## 11. Delivery order (small PRs)

| PR | Content | Depends on |
| --- | --- | --- |
| 1 | CI job, `test` script, contract test harness, `Idempotency-Key`, typed errors, i18n audit (M2, M8, M11) | none |
| 2 | Shell: `AmbientBackground`, `FloatingNav`, FAB, Create sheet, role tab config, usePermissions and entitlements | 1 |
| 3 | Login redesign (G1), offline capsule, session tests, Maestro P0 | 1, design G1 |
| 4 | Today (G6), context sheet, Projects list, Project detail, pickers, skeletons | 2, B3, design G6 |
| 5 | Site request data layer and draft machine against a mock server | 1 |
| 6 | Material request form (G2), review dialog, validation, submit | 5, B1, B2, design G2 |
| 7 | Requests list and detail with timeline (G3), cancel, edit as new | 6, B4 |
| 8 | Photo pipeline UI (G4), linking, viewer, Maestro P3 | 6, D3 |
| 9 | Optional: superintendent queue (confirm, return, reject) | 7, D5 |
| 10 | Pixel pass and Arabic pass for all P0 to P3 screens | all |

Estimate for one developer plus a designer for the G-items: roughly 4 to 6 weeks, dominated by the pixel and Arabic passes and by waiting on B1 and B2.

---

## 12. Decisions needed

| ID | Decision | Recommendation |
| --- | --- | --- |
| D1 | Price rule for site requests (B1) | Backend makes it optional for site roles and derives it. |
| D2 | Cost code for the foreman (B2) | Server default from the work package. |
| D3 | `entityType` for file links | `site_request`. |
| D4 | Settings and bell placement in the shell | Settings under the context sheet profile row; bell hidden until Phase 4. |
| D5 | Include the superintendent confirm queue in this release | Yes, it completes the loop and creates the PR. |
| D6 | Confirm Obsidian Liquid as the mobile design language | Yes. |
| D7 | FlashList adoption | Yes for Today feed and Projects (project plan already lists it). |
| D8 | Offline writes | Out of scope; drafts only, until backend replay is agreed. |

## 13. Risks
- B1 and B2 stall Phase 2 submission; mock until resolved and do not ship a workaround.
- Missing artboards (G1 to G9) make "pixel perfect" undefined for most P0 to P3 screens; design them first.
- Hand-typed DTOs drift from the backend (B5); the contract test is the guard.
- Android blur and performance on low-end devices; keep the solid fallback and measure early.
- Cairo time zone for `neededByDate`: compute "today" in `Africa/Cairo`, not the device zone, or the server will reject valid dates near midnight.
