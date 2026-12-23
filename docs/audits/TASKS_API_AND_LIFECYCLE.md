# Platform Tasks API and Lifecycle (PLT-220)

Base route: `/api/v1/platform/tasks`. All endpoints are tenant-scoped from the authenticated token; the frontend never sends a tenant ID. Writes use `Idempotency-Key` and task mutations use `If-Match` with the task `rowVersion`.

## Lifecycle

| Kanban column | Backend status | Allowed transitions |
| --- | --- | --- |
| To do | `open` | `start` → `in_progress`, `snooze` → `snoozed` (future time), `complete` → `done`, `cancel` → `cancelled`, `reassign` |
| In progress | `in_progress` | `snooze`, `complete`, `cancel`, `reassign` |
| Waiting on others | `snoozed` | `resume` → `open`, `complete`, `cancel`, `reassign` |
| Done today | `done` | final |
| Hidden | `cancelled` | final |

- Each transition writes `platform.task_status_history` and an audit entry (`task.*`) in the same transaction.
- `done` and `cancelled` are final and never return to the board.
- The list endpoint defaults to the active board: cancelled tasks are excluded and `done` tasks are limited to the current tenant-local day (`completed_at` compared using the tenant time zone). Column counts and due-today counts cover the full matching dataset, not just the loaded page. The Done today count ignores board filters (module, search, project, assignee) and always shows all visible tasks completed today.
- `TaskSnoozeReleaseJob` (`platform_task_snooze_release`, every minute per tenant) returns `snoozed` tasks whose `snoozed_until <= now` to `open`.

## Endpoints

- `GET /`: filters `status`, `kind`, `projectId`, `dueBefore`, `assigneeId`, `module`, `completedToday`, `search`, `cursor`, `limit` (1–100). Returns `items`, `counts` (`todo/doing/waiting/done/total`), `dueToday`, `nextCursor`. Keyset pagination is `(created_at, id)` descending.
- `GET /{id}`: task details. Visible to the assignee, or to `platform.task.view_all` within visible projects.
- `POST /`: manual task, requires `platform.task.create`, returns `201` + `ETag`.
- `POST /{id}/start|complete|snooze|resume|reassign|cancel`: lifecycle actions with `If-Match`. Allowed for the assignee or `platform.task.manage`. `snooze` requires a future `snoozedUntil`; `reassign` validates the target is an active project member.
- `GET /{id}/comments`: `entityType=platform.task`. External users only receive `shared_external` comments.
- `POST /{id}/comments`: requires `platform.comment.create`; stores optional `mentionedUserIds`, adds author/assignee/mention watchers in `platform.record_watchers`, and enqueues an in-app notification (`task.comment.created`) to other watchers.
- `PATCH /{id}/comments/{commentId}`: author within 15 minutes, or `platform.comment.moderate` at any time. Sets `edited_at`.
- `DELETE /{id}/comments/{commentId}`: soft delete (`deleted_at`). Author or `platform.comment.moderate`.

## Permissions

- View own tasks: authenticated, scoped to project/record visibility.
- View other users' tasks: `platform.task.view_all` (within visible projects).
- Create manual tasks: `platform.task.create`.
- Manage/reassign/cancel other users' tasks: `platform.task.manage`.
- Add comments: `platform.comment.create`.
- Moderate comments: `platform.comment.moderate`.

## System tasks

- Approval assignment projects one task per resolved approver with source key `approval:{stepId}:{approverId}`; the unique partial index `(tenant_id, source_key)` makes redelivery a no-op.
- Approval outcome completes the deciding approver's task and cancels the other open approval tasks for the same source record.
- Tasks never copy financial amounts from source records. The source summary returns module, entity type/id, approval record number and a safe link.

## Attachments

Task attachments use Platform Files with `entityType=platform.task` and `entityId=taskId`: upload through the existing upload flow, list by entity, and download through the authorized file download endpoint. No file blobs are stored in task rows.
