# BONYAN Mobile — Screen & Overlay Inventory

> Aligned 1-to-1 with all 14 Mobile Frames in `Construction Connect Mobile.html` (**Obsidian Liquid v0.2**) plus essential field operational detail screens.

## 1. Primary Navigation & Overlays

| ID | Design System Frame | Expo Router Path / Component | Primary Personas | Data Dependencies |
|---|---|---|---|---|
| S-01 | Auth / Session Gate | `/(auth)/login` | All | `POST /platform/auth/login`, `GET /platform/auth/me`, `GET /platform/me/permissions` |
| S-02 | **Dashboard (Above & Below Fold, EN & AR RTL)** (Frames 5, 6, 7) | `/(app)/(tabs)/index` | All | `reporting/projects/{id}/dashboard`, `reporting/exceptions`, `reporting/approval-backlog`, `cash/forecast`, `notifications/inbox/unread-count`, `context` |
| S-03 | **Context Switcher Sheet** (Frame 8) | `ContextSwitcher` (in `/(app)/(tabs)/index`) | All | `core/projects`, `platform/auth/me` |
| S-04 | **Quick Create Sheet (`Capture`)** (Frame 9) | `QuickCreateSheet` (from `FloatingTabBar` `Create` FAB) | All (role-filtered) | `platform/me/permissions` ("hide, never disable") |
| S-05 | **Navigation Drawer** (Board 3) | `NavigationDrawer` (from Home / App shell) | All (role-filtered) | Links to Dashboard, Projects, Tasks, Approvals, Purchase Orders, Deliveries, Daily Reports, Finance, Sync, Settings |

## 2. Projects, Trades, Tasks & Inspections

| ID | Design System Frame | Expo Router Path | Primary Personas | Data Dependencies |
|---|---|---|---|---|
| S-06 | **Projects List** (Frame 10) | `/(app)/(tabs)/projects` | All | `GET /core/projects` |
| S-07 | **Project Detail** (Frame 11) | `/(app)/projects/[id]` | All | `GET /core/projects/{id}`, `GET /reporting/projects/{id}/dashboard`, `GET /reporting/projects/{id}/trade-scorecard` |
| S-08 | **Trade Detail** (Frame 12) | `/(app)/projects/[id]/trades/[workPackageId]` | Site Engineer, PM | `GET /reporting/projects/{id}/trade-scorecard/{workPackageId}`, `GET /planning/work-packages/{workPackageId}/stages`, `GET /planning/progress-entries` |
| S-09 | **Tasks Board** (Frame 13) | `/(app)/(tabs)/tasks` | Site Engineer, PM | `GET /planning/projects/{projectId}/schedule`, `GET /planning/site-requests`, `GET /planning/progress-entries` |
| S-10 | **Inspection / Stage Checklist** (Frame 14) | `/(app)/inspections/[id]` | Site Engineer, PM | `GET /planning/work-packages/{workPackageId}/stages`, `POST /planning/progress-entries`, `PhotoEvidencePicker` |

## 3. Site Execution, Procurement & Deliveries

| ID | Design System Frame | Expo Router Path | Primary Personas | Data Dependencies |
|---|---|---|---|---|
| S-11 | **Daily Report** (Frame 18) & List | `/(app)/site-reports/index`, `/(app)/site-reports/new` | Site Engineer, PM | `GET/POST /planning/daily-reports`, `PATCH /planning/daily-reports/{id}`, `POST /{id}/submit`, `files` |
| S-12 | Progress Log & Record | `/(app)/progress/index` | Site Engineer, PM | `GET/POST /planning/progress-entries`, `GET /planning/projects/{projectId}/schedule` |
| S-13 | Site / Material Request Create & Detail | `/(app)/requests/index`, `/(app)/requests/new`, `/(app)/requests/[id]` | Site Engineer, PM, Procurement | `GET/POST /planning/site-requests`, `POST /procurement/purchase-requests`, `GET /{id}`, `POST /{id}/submit`, `files` |
| S-14 | Purchase Orders List & Detail | `/(app)/purchase-orders/index`, `/(app)/purchase-orders/[id]` | PM, Procurement, Site Engineer | `GET /procurement/purchase-orders`, `GET /procurement/purchase-orders/{id}` |
| S-15 | Receive Delivery (GRN + Photo Receipt) | `/(app)/deliveries/receive` | Site Engineer, Storekeeper, PM | `GET /procurement/purchase-orders/{id}`, `GET/POST /procurement/goods-receipts`, `files` |

## 4. Approvals, Notifications, Finance & Diagnostics

| ID | Design System Frame | Expo Router Path | Primary Personas | Data Dependencies |
|---|---|---|---|---|
| S-16 | **Approvals Inbox** (Frame 15) | `/(app)/(tabs)/approvals` (aliased from `/(app)/approvals`) | PM, Procurement, Finance, Owner | `GET /reporting/approval-backlog`, `GET /reporting/exceptions`, `GET /platform/notifications/inbox` |
| S-17 | **Procurement / Entity Approval** (Frame 16) | `/(app)/approvals/[id]` | PM, Procurement, Finance, Owner | `GET /platform/approvals/instances/{id}`, `POST .../approve`, `POST .../reject` (`If-Match`), `GET /procurement/purchase-requests/{id}`, `GET /procurement/rfqs/{id}/comparison` |
| S-18 | **Cost and Cash (`Finance`)** (Frame 17) | `/(app)/cash/index` & `/(app)/certificates/index` | Owner, Finance, PM | `GET /cash/forecast`, `GET /cash/payables`, `GET /cash/receivables`, `GET /cost/ledger/summary` (Certificates section marked backend-pending on `Contracts`) |
| S-19 | Notifications Center | `/(app)/notifications/index` | All | `GET /platform/notifications/inbox`, `/unread-count`, `POST /{id}/read`, `POST /read-all` |
| S-20 | Sync Diagnostics & Account Settings | `/(app)/sync/index`, `/(app)/(tabs)/settings` | All | `useOfflineOutboxStore`, `useOnlineStatus`, `platform/auth/me`, `platform/me/permissions` |
