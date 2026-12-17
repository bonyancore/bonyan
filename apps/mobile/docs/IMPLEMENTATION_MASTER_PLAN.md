# BONYAN Mobile — Implementation Master Plan (Executed Baseline)

> Reconciled against `apps/mobile/`, `contracts/openapi/v1.d.ts` (299 paths / 359 operations), live C# `backend/src/Modules/*/*.Api/*.cs` (366 operations across 8 registered modules), and `apps/mobile/docs/Construction Connect Mobile.html` (**Obsidian Liquid v0.2** Design System).

## 1. Scope & Primary Money Loop

BONYAN Mobile is the Arabic-first, RTL-by-default field execution companion for Egypt and Saudi Arabia construction teams.

**Primary Loop:**
`Site Request (PLN-203) / Purchase Request (PRC-401..403) → RFQ & Approval (PRC-406 / Platform Approvals) → Purchase Order (PRC-407..408) → Goods Receipt & Photo Evidence (PRC-409) → Daily Site Report & Verified Progress (PLN-202, PLN-204) → Cost Ledger & Earned Value (CST-201..206) → Payables/Receivables & 13-Week Cash Forecast (CSH-201..202)`

*(Downstream Client/Subcontractor Payment Certificates & Retention depend on `Contracts` and `Subcontracts` backend modules, which currently have `0` `.cs` files and are explicitly surfaced as backend-pending sections without fabricated figures.)*

## 2. Non-Negotiable Architecture Rules

1. **Mobile-only workspace boundary:** All client changes reside strictly inside `apps/mobile/`. Backend contracts and OpenAPI files are consumed read-only.
2. **Arabic-first & RTL default:** `defaultLanguage = 'ar'` with full EN/AR parity via `react-i18next` and logical RTL spacing (`ms-*`, `me-*`, `ps-*`, `pe-*`, `start-*`, `end-*`). Western tabular numerals (`Geist` `tabular-nums`) are preserved in both languages for amounts, quantities, dates, and codes.
3. **Obsidian Liquid v0.2 Design System:**
   - Single dark theme (`#090C10` canvas, `#10161D` solid surface, `#161D26` elevated card gradient, `#F0A04B` Ember accent).
   - **Glass is chrome, never content:** `GlassSurface` is restricted to `FloatingTabBar`, `AppBar`, `BottomSheet`, `NavigationDrawer`, `Dialog`, and `Toast` (at most 2 glass layers on screen). Lists, forms, KPIs, and financial content use `ElevatedCard` or `SolidSurface`.
   - **Hide, never disable (Permission-aware UX):** Navigation tabs, quick-create actions, and approval decision buttons that the current user lacks permission to perform are omitted from the UI; backend authorization remains authoritative.
4. **Tenant, user, and project isolation:**
   - Every TanStack Query key starts with `[tenantId, userId]`.
   - Local drafts (`usePrDraftStore`) and durable offline outbox items (`useOfflineOutboxStore` backed by `expo-sqlite/kv-store`) carry `tenantId` and `userId` and quarantine/clear mismatched state on logout or session switch.
5. **Concurrency & Idempotency:**
   - Mutations requiring optimistic concurrency (`POST /platform/approvals/instances/{id}/approve|reject`, `PATCH /planning/daily-reports/{id}`, `POST /planning/daily-reports/{id}/submit`, `POST /planning/site-requests/{id}/submit`, etc.) pass `If-Match` from the authoritative `ETag` / `rowVersion`.
   - Creation and submission endpoints pass deterministic `Idempotency-Key` headers per logical attempt.

## 3. Phase Status Summary

| Phase | Scope | Status |
|---|---|---|
| **Phase 0** | Repo, OpenAPI, C# Backend & Design System reconciliation + 8 docs | Completed |
| **Phase 1** | Auth/session lifecycle, `[tenantId, userId]` query keys, `Idempotency-Key` & `If-Match`, Arabic-first i18n | Completed |
| **Phase 2** | 4-Tab `FloatingTabBar` + Quick Create FAB + `NavigationDrawer` + Full Dashboard (`Today`), Projects, Project Detail & Trade Detail | Completed |
| **Phase 3** | Site Requests (`PLN-203`) & Purchase Requests (`PRC-401..403`) with unit price, photo evidence & durable drafts | Completed |
| **Phase 4** | Purchase Orders (`versions[]` & `{ items }`) + Line-level Goods Receipt (`PRC-409`) & Photo Evidence + Bulk Sync support | Completed |
| **Phase 5** | Structured Daily Site Reports (`PLN-204` 6-section flow) + Tasks Board (`PLN-201` Schedule Activities) + Progress & Work-Package Stage Inspections (`PLN-202`) | Completed |
| **Phase 6** | Unified Approvals Inbox (`Approvals \| Alerts \| Done` via `reporting/approval-backlog`, `reporting/exceptions`, `notifications/inbox`) & Procurement Approval Detail (`rfqs/{id}/comparison` + `If-Match` decision) | Completed |
| **Phase 7** | Finance (`Cost & Cash` — live `Cash.Api` 13-week forecast, payables/receivables & `Cost.Api` ledger summary; honest backend-pending state for `Contracts` Certificates/Retention) | Completed |
| **Phase 8** | Durable `expo-sqlite/kv-store` Offline Outbox, retry/backoff worker, session isolation & Sync Diagnostics screen | Completed |
