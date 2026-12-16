# BONYAN Mobile — API Integration Matrix

> Every row verified against `contracts/openapi/v1.d.ts` and `backend/src/Modules/*/*.Api/*.cs`. Zero guessed paths.

| Feature / Screen | User Action | HTTP Method + Exact Path | Request Body / Params | Response Envelope / Type | Permission | Concurrency / Idempotency | Offline Policy |
|---|---|---|---|---|---|---|---|
| Auth / Login | Sign in | `POST /api/v1/platform/auth/login` | `LoginRequest` (`email`, `password`, `mfaCode?`) | `AuthTokenResponse` | Public | — | Online-only |
| Auth / Refresh | Rotate tokens | `POST /api/v1/platform/auth/refresh` | `RefreshTokenRequest` | `AuthTokenResponse` | Public | Single-flight mutex | Online-only |
| Auth / Logout | Revoke session | `POST /api/v1/platform/auth/logout` | — | `204 No Content` | Authenticated | — | Best-effort + local wipe |
| Auth / Identity | Current profile | `GET /api/v1/platform/auth/me` | — | `UserProfileResponse` | Authenticated | — | Cached (`[tenantId, userId]`) |
| Auth / RBAC | Effective permissions | `GET /api/v1/platform/me/permissions` | `query: { projectId? }` | `MePermissionsResponse` | Authenticated | — | Cached |
| Auth / Plan | Entitlements | `GET /api/v1/platform/entitlements/me` | — | `EntitlementSnapshotDto` | Authenticated | — | Cached |
| Projects / List | List projects | `GET /api/v1/core/projects` | `query: { status?, projectType?, q?, cursor?, limit? }` | `ProjectPage` (`{ items, nextCursor, hasMore }`) | `core.project.read` | — | Cached |
| Projects / Detail | Project overview | `GET /api/v1/core/projects/{id}` | `path: { id }` | `ProjectDetail` | `core.project.read` | — | Cached |
| Context / Zones | Zone hierarchy | `GET /api/v1/core/projects/{id}/zones` | `path: { id }` | `ZoneSummary[]` | `core.zone.read` | — | Cached |
| Context / Work Packages | List work packages | `GET /api/v1/core/work-packages` | `query: { projectId?, status?, tradeId?, cursor?, limit? }` | `WorkPackagePage` (`{ items, nextCursor, hasMore }`) | `core.work_package.read` | — | Cached |
| Context / Units | List units | `GET /api/v1/core/units` | `query: { dimension?, isActive? }` | `UnitSummary[]` | `core.unit.read` | — | Cached |
| Context / Cost Codes | Cost code tree | `GET /api/v1/core/cost-codes/tree` | — | `CostCodeSummary[]` | `core.cost_code.read` | — | Cached |
| Dashboard / Summary | Project KPIs | `GET /api/v1/reporting/projects/{projectId}/dashboard` | `path: { projectId }` | `ProjectDashboardDto` | `reporting.dashboard.view` | — | Cached |
| Dashboard / Trades | Trade scorecard | `GET /api/v1/reporting/projects/{projectId}/trade-scorecard` | `path: { projectId }` | `TradeScorecardRowDto[]` | `reporting.dashboard.view` | — | Cached |
| Trade Detail | Single trade KPI | `GET /api/v1/reporting/projects/{projectId}/trade-scorecard/{workPackageId}` | `path: { projectId, workPackageId }` | `TradeScorecardRowDto` | `reporting.dashboard.view` | — | Cached |
| Dashboard / Alerts | Critical exceptions | `GET /api/v1/reporting/exceptions` | `query: { projectId?, state?, severity?, limit? }` | `ExceptionDto[]` | `reporting.exception.view` | — | Cached |
| Alerts / Acknowledge | Acknowledge alert | `POST /api/v1/reporting/exceptions/{id}/acknowledge` | `path: { id }` | `ExceptionDto` | `reporting.exception.manage` | `If-Match` required | Online-only |
| Approvals / Inbox | Pending backlog | `GET /api/v1/reporting/approval-backlog` | `query: { projectId?, recordType?, approverUserId?, isOverdue? }` | `ApprovalBacklogRowDto[]` | `reporting.approval_backlog.view` | — | Cached |
| Approvals / Detail | Approval instance | `GET /api/v1/platform/approvals/instances/{id}` | `path: { id }` | `ApprovalInstanceDto` + `ETag` | `platform.approval.view_all` | Returns `ETag` / `rowVersion` | Online-only |
| Approvals / Approve | Approve step | `POST /api/v1/platform/approvals/instances/{id}/approve` | `ApprovalDecisionRequest` (`{ comment }`) | `ApprovalInstanceDto` | `platform.approval.decide` | **`If-Match` required** | Online-only |
| Approvals / Reject | Reject step | `POST /api/v1/platform/approvals/instances/{id}/reject` | `ApprovalDecisionRequest` (`{ comment }`) | `ApprovalInstanceDto` | `platform.approval.decide` | **`If-Match` required** | Online-only |
| Site Requests / List | Field requests | `GET /api/v1/planning/site-requests` | `query: { projectId* }` | `SiteRequestDto[]` | `planning.site_request.view` | — | Cached |
| Site Requests / Create | Unpriced site need | `POST /api/v1/planning/site-requests` | `CreateSiteRequestInput` | `SiteRequestDto` | `planning.site_request.create` | **`Idempotency-Key` required** | Draft + Outbox |
| Site Requests / Submit | Submit site request | `POST /api/v1/planning/site-requests/{id}/submit` | `path: { id }` | `SiteRequestDto` | `planning.site_request.submit` | **`If-Match` required** | Outbox / Reconciled |
| Procurement / Create PR | Create priced PR | `POST /api/v1/procurement/purchase-requests` | `CreatePurchaseRequest` | `PurchaseRequestDetails` | `procurement.pr.create` | `Idempotency-Key` | Draft + Reconciled |
| Procurement / PR Detail | View PR | `GET /api/v1/procurement/purchase-requests/{id}` | `path: { id }` | `PurchaseRequestDetails` | `procurement.pr.read` | — | Cached |
| Procurement / Submit PR | Submit priced PR | `POST /api/v1/procurement/purchase-requests/{id}/submit` | `path: { id }` (`amount > 0`) | `PurchaseRequestDetails` | `procurement.pr.submit` | `Idempotency-Key` | Online / Reconciled |
| Procurement / RFQ Quotes | Compare quotes | `GET /api/v1/procurement/rfqs/{id}/comparison` | `path: { id }` | `RfqComparisonDetails` | `procurement.rfq.read` | — | Cached |
| Purchase Orders / List | Project POs | `GET /api/v1/procurement/purchase-orders` | `query: { projectId*, status?, page?, pageSize? }` | `PurchaseOrderListPage` (`{ items, ... }`) | `procurement.po.read` | — | Cached |
| Purchase Orders / Detail | PO + versions/lines | `GET /api/v1/procurement/purchase-orders/{id}` | `path: { id }` | `PurchaseOrderDetails` (`versions[]`) | `procurement.po.read` | — | Cached |
| Deliveries / List GRNs | Project receipts | `GET /api/v1/procurement/goods-receipts` | `query: { projectId*, purchaseOrderId?, page?, pageSize? }` | `GoodsReceiptListPage` (`{ items, ... }`) | `procurement.grn.read` | — | Cached |
| Deliveries / Receive | Record GRN | `POST /api/v1/procurement/goods-receipts` | `CreateGoodsReceiptRequest` | `GoodsReceiptDetails` | `procurement.grn.create` | `Idempotency-Key` + `clientRef` | Outbox-queued |
| Deliveries / Bulk Sync | Batch offline GRN | `POST /api/v1/procurement/goods-receipts/:bulk` | `CreateGoodsReceiptRequest[]` | `207 Multi-Status` | `procurement.grn.create` | `clientRef` per receipt | Outbox batch |
| Daily Reports / List | Project reports | `GET /api/v1/planning/daily-reports` | `query: { projectId* }` | `DailyReportDto[]` | `planning.daily_report.view` | — | Cached |
| Daily Reports / Create | Open daily report | `POST /api/v1/planning/daily-reports` | `{ projectId, reportDate }` | `DailyReportDto` + `ETag` | `planning.daily_report.edit` | **`Idempotency-Key` required** | Outbox-queued |
| Daily Reports / Edit | Save sections | `PATCH /api/v1/planning/daily-reports/{id}` | `{ weather, manpowerTotal, workStopped, summaryNote }` | `DailyReportDto` + `ETag` | `planning.daily_report.edit` | **`If-Match` required** | Outbox-queued |
| Daily Reports / Submit | Submit report | `POST /api/v1/planning/daily-reports/{id}/submit` | `path: { id }` | `DailyReportDto` | `planning.daily_report.submit` | **`If-Match` required** | Online / Outbox |
| Tasks / Schedule | Project activities | `GET /api/v1/planning/projects/{projectId}/schedule` | `path: { projectId }` | `ScheduleDto` | `planning.schedule.view` | — | Cached |
| Inspections / Stages | Work-package stages | `GET /api/v1/planning/work-packages/{workPackageId}/stages` | `path: { workPackageId }, query: { projectId* }` | `WorkPackageStageDto[]` | `planning.progress.view` | — | Cached |
| Progress / List | Progress entries | `GET /api/v1/planning/progress-entries` | `query: { projectId* }` | `ProgressEntryDto[]` | `planning.progress.view` | — | Cached |
| Progress / Create | Log progress | `POST /api/v1/planning/progress-entries` | `CreateProgressEntryInput` | `ProgressEntryDto` | `planning.progress.create` | **`Idempotency-Key` required** | Outbox-queued |
| Finance / Cash Forecast | 13-week cash in/out | `GET /api/v1/cash/forecast` | `query: { projectId*, startWeek?, weeks? }` | `CashForecastView` | `cash.forecast.view` | — | Cached |
| Finance / Payables | Project payables | `GET /api/v1/cash/payables` | `query: { projectId?, paidOnly?, pageSize? }` | `{ items: PayableDto[], hasMore }` | `cash.payable.view` | — | Cached |
| Finance / Receivables | Project receivables | `GET /api/v1/cash/receivables` | `query: { projectId?, receivedOnly?, pageSize? }` | `{ items: ReceivableDto[], hasMore }` | `cash.receivable.view` | — | Cached |
| Finance / Cost Summary | 4-state cost ledger | `GET /api/v1/cost/ledger/summary` | `query: { projectId*, periodId? }` | `CostLedgerSummaryDto` | `cost.ledger.view` | — | Cached |
| Files / Upload | Start upload | `POST /api/v1/platform/files/uploads` | `CreateUploadRequest` | `CreateUploadResponse` | `platform.file.upload` | — | Retryable |
| Files / Complete | Finalize upload | `POST /api/v1/platform/files/{id}/complete` | `path: { id }` | `CompleteUploadResponse` | `platform.file.upload` | Idempotent | Retryable |
| Files / Link | Attach to entity | `POST /api/v1/platform/files/{id}/links` | `CreateFileLinkRequest` | `FileLinkDto` | `platform.file.link` | Duplicate-safe | Outbox-queued |
| Notifications / Inbox | List notifications | `GET /api/v1/platform/notifications/inbox` | `query: { unreadOnly?, cursorCreatedAt?, cursorId?, pageSize? }` | `{ items: NotificationDto[], hasMore, ... }` | `platform.notification.view` | — | Cached |
| Notifications / Unread | Unread badge count | `GET /api/v1/platform/notifications/inbox/unread-count` | — | `{ unreadCount: number }` | `platform.notification.view` | — | Cached |
| Notifications / Read | Mark one / all read | `POST /api/v1/platform/notifications/inbox/{id}/read` & `/read-all` | `path: { id }` | `200` / `{ updated }` | `platform.notification.view` | Idempotent | Online-only |

## Documented Backend Gaps (Not Built in C# Yet)
- **Payment Certificates (مستخلصات) & Retention (`Contracts` / `Subcontracts`):** `0` `.cs` files in backend.
- **Purchase Request Collection (`GET /api/v1/procurement/purchase-requests`):** Not exposed yet (use `GET /api/v1/planning/site-requests` for field requests and `GET /api/v1/reporting/approval-backlog` for pending PR approvals).
- **Formal Snagging / Closeout (`Closeout`):** `0` `.cs` files in backend.
