# BONYAN Mobile — Persona & Permission Matrix

> Rule from **Obsidian Liquid v0.2** & Master Plan §13: *"Client-side permissions are UX only; backend authorization is mandatory. Hide, never disable: tabs, quick actions, and approval controls that the signed-in role cannot use are omitted from the UI."*

## 1. Effective Permission Evaluation

Mobile queries `GET /api/v1/platform/me/permissions?projectId={activeProjectId}` and receives `MePermissionsResponse` (`permissions: string[]`, `effectiveRoles: string[]`).

## 2. Capability-to-Permission Mapping

| Capability / UI Element | Backend Permission Key(s) | UI Behavior When Missing |
|---|---|---|
| Projects List & Detail | `core.project.read` | Shows unauthorized / empty project prompt |
| Project Contract Value | Field-level server redaction (`contractValueAmount === null`) | Displays `Restricted for field roles` (`مقيدة لأدوار الموقع`) |
| Zones & Work Packages | `core.zone.read`, `core.work_package.read` | Hides picker trigger & displays restricted subtitle |
| Units & Cost Codes | `core.unit.read`, `core.cost_code.read` | Hides catalog sheet open action |
| Dashboard KPIs & Trade Scorecard | `reporting.dashboard.view` | Renders field context & personal tasks without restricted executive KPIs |
| Critical Alerts (`Exceptions`) | `reporting.exception.view` (read), `reporting.exception.manage` (ack/dismiss) | Hides alert section or hides acknowledge action |
| Approvals Tab & Inbox | `reporting.approval_backlog.view` or `platform.approval.view_all` or `platform.approval.decide` | Falls back to Notifications/Inbox view when user is not an approver |
| Approve / Reject Buttons | `platform.approval.decide` | **Omitted** ("hide, never disable"); read-only view shown |
| Quick Create: Site Request | `planning.site_request.create` or `procurement.pr.create` | Action row omitted from Quick Create sheet |
| Quick Create: Daily Report | `planning.daily_report.edit` or `planning.daily_report.create` | Action row omitted from Quick Create sheet |
| Quick Create: Progress / Photo Update | `planning.progress.create` | Action row omitted from Quick Create sheet |
| Quick Create: Delivery Received | `procurement.grn.create` | Action row omitted from Quick Create sheet |
| Purchase Orders | `procurement.po.read` | Drawer item & PO cards omitted if unauthorized |
| Finance (`Cost & Cash`) | `cash.forecast.view` or `cost.ledger.view` or `cash.payable.view` | Finance drawer item & Cash KPI card omitted for field-only roles |

## 3. Primary Field & Management Personas

1. **Site Engineer / Foreman:**
   - Primary Tabs: `Home`, `Projects`, `Tasks`, `Approvals/Inbox`
   - Quick Create: `Daily report`, `Material request`, `Progress / Photo update`, `Delivery received`
   - Financial rates, cash balances, and contract values hidden cleanly when server omits permissions/amounts.
2. **Project Manager:**
   - Primary Tabs: `Home`, `Projects`, `Tasks`, `Approvals`
   - Reviews daily reports, trade progress, exceptions, purchase requests, and POs; decides assigned approvals.
3. **Procurement Officer:**
   - Primary Tabs: `Home`, `Projects`, `Tasks`, `Approvals`
   - Reviews site/purchase requests, compares RFQ supplier quotes, inspects POs and goods receipts.
4. **Owner / Executive / Financial Controller:**
   - Accesses `Finance` (`Cost & Cash` 13-week forecast, 4-state cost ledger, payables/receivables) and high-value `Approvals`.
