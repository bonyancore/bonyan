# Tasks Kanban Backend Integration Audit (PLT-220)

This document records the Phase 0 repository/contract audit and the implemented Platform Tasks wiring against `apps/web/docs/Tasks_Kanban_Backend_Integration_Data_Wiring_Plan.md`.

## 1. Phase 0 audit findings

Before this change:

- `apps/web/src/features/tasks/*` read mock board data through `getBoard()` using `@/mocks/tasks` and `@/mocks/session`; comments, attachments, due-today and drag-and-drop only changed local React state.
- No Platform task tables, service, API endpoints, task DTOs, approval task projection, snooze release job or task status history existed.
- `platform.task.*` and `platform.comment.*` permissions were already present in `PlatformPermissions.Catalog` and `MasterRoleTemplates`, but no tables or endpoints consumed them.
- Reusable infrastructure: tenant-scoped raw Npgsql service pattern (`PostgresApprovalService`), RLS helper (`EnableTenantRowLevelSecurity`), audit writer (`IAuditLog`), outbox events (`ApprovalRequestedEventV1`, `ApprovalOutcomeEvent`), Platform Files (`uploadPlatformFile`, `listFilesByEntity`, `getFileDownloadUrl`), tenant timezone helper, `openapiRequest` + generated contracts, TanStack Query tenant keys, active-project context.

## 2. Implemented backend contract

Base route: `/api/v1/platform/tasks` (registered under the existing Platform module, module code `platform`). Full lifecycle and API notes are in `docs/audits/TASKS_API_AND_LIFECYCLE.md`.

| Method | Route | Endpoint name | Permission / notes |
| --- | --- | --- | --- |
| GET | `/api/v1/platform/tasks` | `ListTasks` | Authenticated. Keyset cursor, filters `status`, `kind`, `projectId`, `dueBefore`, `assigneeId`, `module`, `completedToday`, `search`, `limit` (1..100); returns items, server counts (`todo/doing/waiting/done/total`), `dueToday`, `nextCursor`. Default board excludes cancelled tasks and older completed tasks; done items are limited to the current tenant-local day. The Done today count ignores board filters and shows all visible tasks completed today. |
| GET | `/api/v1/platform/tasks/{id}` | `GetTask` | Assignee, or `platform.task.view_all` within visible projects. |
| POST | `/api/v1/platform/tasks` | `CreateTask` | `platform.task.create`; `Idempotency-Key` required; returns `201` + `ETag`. |
| POST | `/api/v1/platform/tasks/{id}/start` | `StartTask` | Assignee or `platform.task.manage`; `If-Match` required (`428`/`412`). |
| POST | `/api/v1/platform/tasks/{id}/complete` | `CompleteTask` | Body `{ note? }`; assignee or manager; `If-Match`. |
| POST | `/api/v1/platform/tasks/{id}/snooze` | `SnoozeTask` | Body `{ snoozedUntil, reason? }`; `snoozedUntil` must be in the future; `If-Match`. |
| POST | `/api/v1/platform/tasks/{id}/resume` | `ResumeTask` | Moves `snoozed` to `open`; assignee or manager; `If-Match`. |
| POST | `/api/v1/platform/tasks/{id}/reassign` | `ReassignTask` | Body `{ assigneeId }`; validates active project member; `If-Match`. |
| POST | `/api/v1/platform/tasks/{id}/cancel` | `CancelTask` | Body `{ reason? }`; final state; `If-Match`. |
| GET | `/api/v1/platform/tasks/{id}/comments` | `ListTaskComments` | `entityType=platform.task`; external users only receive `shared_external`. |
| POST | `/api/v1/platform/tasks/{id}/comments` | `CreateTaskComment` | `platform.comment.create`; `Idempotency-Key` required; adds author/assignee/mention watchers and notifies watchers in-app. |
| PATCH | `/api/v1/platform/tasks/{id}/comments/{commentId}` | `UpdateTaskComment` | `platform.comment.create`. Author within 15 minutes, or `platform.comment.moderate` at any time; sets `edited_at`; `Idempotency-Key` required. |
| DELETE | `/api/v1/platform/tasks/{id}/comments/{commentId}` | `DeleteTaskComment` | `platform.comment.create`. Author or `platform.comment.moderate`; soft delete; `Idempotency-Key` required. |

Get endpoints are registered in `EndpointCoverageRegistry`, `ApiTenantIsolationTests` cases, and all endpoints/schemas are in OpenAPI (`contracts/openapi/v1.json`, `contracts/openapi/v1.d.ts`).

## 3. Data model

Migrations `20261218120000_AddPlatformTasks` and `20261221120000_ExtendPlatformTasks` add tenant-scoped tables with forced RLS (`tenant_id = current_setting('app.tenant_id')`):

- `platform.tasks`: task identity/number, kind, localized title code/params + `title_text`, description, status, priority, due date, snooze fields, completion fields, assignee/assigned_by, project, source (`entity_type`, `entity_id`, `link`), `source_key`, row version, audit timestamps.
- `platform.task_status_history`: per-transition record (from/to status, actor, note, timestamp).
- `platform.task_comments`: task comments with visibility (`internal` / `shared_external`), `mentioned_user_ids`, soft delete and edited timestamps.
- `platform.record_watchers`: shared watcher design (`platform.task` entity type, source `author`/`assignee`/`approver`/`mention`), unique per entity+user.
- `platform.task_number_sequences`: per-tenant `TSK-#####` numbering.
- `platform.notification_templates`: adds `task.comment.created` in English and Arabic for watcher notifications.

Indexes cover tenant+number (unique), tenant+source key (unique partial), assignee/status/due, project/status, entity type/id, completion and snooze scans. Composite foreign keys reference `platform.users(tenant_id, id)`; project FK references `core.projects(tenant_id, id)` only. Grants for the `app` role and a non-destructive seed of task/comment permissions and system-role grants are included.

## 4. Task lifecycle

Kanban column mapping: `todo = open`, `doing = in_progress`, `waiting = snoozed`, `done = done`; `cancelled` is hidden.

- `open` → `in_progress` (start), `snoozed` (snooze), `done` (complete), `cancelled` (cancel).
- `in_progress` → `snoozed`, `done`, `cancelled`.
- `snoozed` → `open` (resume, or snooze release), `done`, `cancelled`.
- `done` and `cancelled` are final.

Each transition writes `task_status_history` and an audit entry (`task.*`) in the same tenant-scoped transaction. Concurrent mutations check `row_version` with `If-Match` and return `412 platform.precondition_failed` without overwriting.

## 5. System tasks, source-key idempotency and snooze job

- Approval projection handlers subscribe to `platform.approval.requested.v1` and approval outcome events. For each resolved approver they create one `approval` task with source key `approval:{stepId}:{approverId}` (unique index deduplicates redelivery), title code `tasks.titles.approval` with `titleParams.recordNumber`, `link=/system/approvals/instances/{instanceId}`, and high priority. No financial amounts are copied.
- Approval outcome completes the deciding approver's task and cancels other open approval tasks for the same source record.
- `TaskSnoozeReleaseJob` (`platform_task_snooze_release`, cron `* * * * *`) returns `snoozed` tasks whose `snoozed_until <= now` to `open`, writing status history and audit.
- `ISystemTaskGateway` creates module tasks idempotently by `source_key`. It chooses the first active project member whose role matches the rule, in order. It creates no task when no active member matches.

| Source event | Task | Assignee rule |
| --- | --- | --- |
| `planning.site_request.confirmed.v1` | `action`, due by needed-by date, high/urgent priority | Procurement officer, fallback project manager |
| `procurement.purchase_request.approved.v1` | `action` | Procurement officer, fallback project manager |
| `contracts.payment_application.submitted.v1` | `review`, high priority | Contracts manager, fallback project manager |
| `contracts.guarantee.expiring.v1` | `action`, high priority within 7 days | Contracts manager, fallback project manager |
| `procurement.invoice.disputed.v1` | `review`, high priority | Procurement officer, finance controller, fallback project manager |
| `cash.shortfall.detected.v1` | `action`, high priority | Finance controller, fallback project manager |
| Reporting exception opens or stays open | `review`, high priority when critical | Project manager, fallback cost/QS engineer |
| `closeout.punch_item.raised.v1` | `snag`, urgent when critical | Superintendent, fallback project manager |

The Closeout module is not implemented in Release 1, so the snag handler is wired but has no producer yet.

Source resolution: `ISystemTaskGateway.ResolveSystemTaskAsync` completes an open system task by `source_key`, writing status history and audit. Closeout punch close (`closeout.punch_item.closed.v1`) resolves the snag task. Guarantee release, renewal and call resolve the matching guarantee expiry task directly in `GuaranteeService`. Reporting exception resolve, payment application certified/cancelled, cash forecast refresh (shortfall), purchase request cancel and supplier invoice dispute resolution now also resolve their source tasks. Planning site request has no cancel/close transition after confirmation, so its task has no resolution event yet.

## 6. Visibility and permissions

- Without `platform.task.view_all`, a user sees only tasks assigned to them.
- With `platform.task.view_all`, a user also sees tasks in projects they can access (`platform.project.view_all` = read all; otherwise active `platform.project_members` rows) and their own project-less tasks.
- Create/reassign validate active users and project membership; project access is required.
- Task actions require assignee or `platform.task.manage`; create requires `platform.task.create`; comments require `platform.comment.create`.
- Comment listing hides non-`shared_external` comments from external-role users; watchers are added idempotently. Comment edit/delete require author rights (15-minute edit window) or `platform.comment.moderate`.
- Tasks return a safe source summary (module, entity type/id, record number, title, link); no source financial amounts are copied into task responses.
- The source summary is hidden when the user lacks the source module view permission (for example `procurement.purchase_request.view` or `reporting.exception.view`). Project access alone is not enough for a known source type.
- Module-owned `ITaskSourceAccessProvider` implementations apply record-level rules before source titles are read: missing records, inaccessible projects, void Docs documents and Planning site requests raised by another user without `planning.site_request.view_all` are hidden.
- `GET /api/v1/guarantees/{id:guid}` and the web detail page `contracts/guarantees/[id]` provide the guarantee source page. Closeout punch items still have no endpoint or page.
- Project cards carry code and name from Core through the read-only `ITaskProjectLookup`; Platform does not read Core tables.

## 7. Frontend integration

- `features/tasks/api.ts` uses `openapiRequest` and generated types for all task/comment calls; mutation calls send `If-Match` from `rowVersion` and `Idempotency-Key`.
- `queries.ts` uses `useInfiniteQuery` for the task list with tenant-aware keys, active project, module filter and search; `useTaskDetail` loads fresh task details.
- `mutations.ts` performs optimistic cache updates across loaded pages with rollback on error; `412` restores previous data and refetches; server counts are used for column badges, list view badges and the due-today header.
- Drag-and-drop maps columns to valid lifecycle actions only (`doing` → start, `done` → complete, `waiting` → snooze prompt requiring a future time, `waiting` → `todo` resume). Unsupported transitions show an error and restore the card.
- The task modal loads real comments and Platform Files attachments (`entityType=platform.task`), supports reassign, cancel, comment add/edit/delete, project-member mentions and downloads via the authorized file endpoint. Source links resolve through an allowlist (`resolveSourceHref`) plus canonical approval instance links only.
- Toolbar keeps the original module filters, adds a search input and has no create action (per plan, no new toolbar action). Board/list views both use API data and offer "Load more" when more pages exist.
- English and Arabic messages cover task kinds, priorities, titles, the snooze dialog, comment edit/delete/mentions, task actions and all new `platform.task_*` / `platform.comment_*` error codes.

## 8. Verification status

- Backend: `Construction.Api` and `Construction.Worker` build with 0 warnings/errors; 141 platform domain tests pass; API smoke test passed for login, list, create, start, snooze, resume, invalid resume (409), comment create/edit/delete, and cancel against local PostgreSQL.
- Migration `20261221120000_ExtendPlatformTasks` applied to local `construction` database; `task.comment.created` templates seeded.
- Frontend: `pnpm --dir apps/web typecheck` passes; ESLint on tasks files and error map passes; `tasks.test.ts` passes (8 tests).
- OpenAPI regenerated (`contracts/openapi/v1.json`, `contracts/openapi/v1.d.ts`); inventory gate passes (549 operations). `pnpm --dir apps/web typecheck` passes.
- Browser check on 2026-12-22 (Next dev server on `http://localhost:3000`, local API on `http://localhost:5045`): login with the seeded admin succeeded. With real records in the `mivida` project, `/en/tasks` showed the board, source chips, module filters and search. The Phase 11 flow was exercised: a task opened, its guarantee source page loaded with real data (`GUA-BROWSER-1`), a comment was added, a task moved to In progress, another was snoozed to 2026-12-23 and showed in Waiting on others, and one task was completed and showed in Done today. The backend task list reported `in_progress`, `snoozed` and `done` with the completion timestamp. The closeout punch item page `/en/site/closeout/punch-items/{id}` loaded with real data (`SNG-01A29B49`).
- Database-backed tests against local PostgreSQL (`LIVE_PG_ENABLED=true`):
  - `MigrationUpgradeSafetyTests`: both tests pass, including RLS enabled/forced checks for the five new task tables.
  - `ApiTenantIsolationTests`, `RawSqlRlsIsolationTests` and `EndpointCoverageGuardTests`: 6/6 pass. Fixes include the RLS migration for `cash.payment_proposals`, seeded VAT/exchange-rate/tax-code lookup data, seeded approval decision, 404 on missing approval instance, seeded return note and guarantee detail coverage.
  - `TasksHttpIntegrationTests`: 4/4 pass. Covers Idempotency-Key requirement/replay, ETag/If-Match (428/412), lifecycle start/complete and final-state conflict, cross-tenant hiding, permission denial, comment create/list/edit/delete, external-user shared comment visibility, moderator edit/delete overrides of the edit window, snooze release through `TaskSnoozeReleaseJob`, and live source title and access providers against seeded records.

## 9. Remaining gaps

- The Closeout module now supports punch items and handover package completion. `POST /api/v1/closeout/handover-packages/complete` publishes `closeout.handover.completed.v1`, which updates retention closeout gate facts. Other closeout workflows (for example warranties) remain outside this release.
- Source-record titles come from module-owned read-only providers (`ITaskSourceTitleProvider`) for Procurement, Contracts, Planning, Reporting, Docs, Cash, Cost and Closeout. Unknown entity types fall back to the task title.
- Planning site request tasks can now be resolved through `POST /api/v1/planning/site-requests/{id}/complete` (`planning.site_request.completed.v1`) or cancellation of a confirmed request (`planning.site_request.cancelled.v1`).
- Browser attachment upload cannot complete with the development in-memory file storage: the upload session is created (HTTP 201), but the returned `memory://` upload URL cannot be fetched by the browser. The frontend now sends the valid `internal` visibility (previous `project` value violated `files_visibility_check`). A browser-fetchable development storage provider is still needed before the upload step can pass end to end.
- OpenAPI inventory gate passes (549 operations).
