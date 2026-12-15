# PLT-209 — Phase 0 Audit and Implementation Status

**Date:** 2026-12-13
**Plan:** `docs/team/PLT-209-FINAL-TECHNICAL-PLAN.md` (Revision 7)
**Branch:** `feat/plt-209-notification-foundation` (from `main` @ `d87be26`)
**Owner:** D2 — Platform Services
**Status:** Audit complete. Foundation work implemented. Later phases blocked by missing approved decisions and missing source contracts.

---

## 1. What was inspected

Code (§4.1):

- `Platform.Core/Domain/Notifications/NotificationRules.cs` — pure policy rules.
- `Platform.Core/Application/Notifications/NotificationPorts.cs` — sender, reader, dispatcher, email and recipient ports.
- `Platform.Infrastructure/Notifications/PostgresNotificationService.cs` — persistence, delivery creation, dispatch.
- `Platform.Infrastructure/Jobs/Runner/NotificationDispatchJob.cs` — every-minute email dispatch.
- `Platform.Infrastructure/Identity/SensitivePermissionGrantedNotificationHandler.cs` — the only registered notification handler.
- `Platform.Api/NotificationEndpoints.cs` — inbox, preferences, template list.
- `Platform.Infrastructure/Persistence/Migrations/20261121130000_AddNotifications.cs` and `20261126030000_AddSensitiveGrantNotificationTemplates.cs`.

Schema and tests:

- Four tables exist: `platform.notification_templates`, `notifications`, `notification_deliveries`, `notification_preferences`.
- Tenant RLS is enabled on all four; global templates (`tenant_id IS NULL`) have a read policy.
- Tests: `NotificationRulesTests`, `SensitiveGrantNotificationHandlerTests`.

## 2. Confirmed existing capabilities

| Plan area | State | Evidence |
|---|---|---|
| Intent + persistence | Present | `NotificationIntent`, `(tenant_id, intent_id, recipient_id)` unique |
| Idempotency per recipient | Present | `ON CONFLICT ... DO NOTHING` + unique constraint |
| Dedupe window and count collapse | Present | `ApplyDedupeAsync`, `DedupeWindow = 24h` |
| Template resolution + `ar`/`en` fallback | Present | `LoadTemplateAsync` orders by tenant override, locale, version |
| Placeholder safety (no expressions, HTML encode) | Present | `NotificationRules.Render` |
| In-app channel | Present | `delivery` row `in_app` = `delivered` |
| Email channel | Present | adapter `ResendEmailSender` or fail-closed `UnavailableEmailSender` |
| Retry schedule | Present | `+1m, +10m, +1h`, then terminal |
| Preferences + mandatory policy | Present | `ChannelAllowed`, `notification_preferences` |
| Quiet hours | Present, partially applied | see gap G3 |
| Inbox API, read, archive, read-all, unread count | Present | `/api/v1/platform/notifications/*` |
| Preference API, template list API | Present | same group; template list needs `platform.notification.manage` |
| Approval + file templates | Seeded | `approval.requested`, `file.available`, `file.quarantined`, `PLT.SECURITY.SENSITIVE_GRANT` |

## 3. Gaps found in the audit

**G1 — No result semantics (§6.3).** `EnqueueAsync` returned `void`. A caller could not tell created, duplicate, suppressed, invalid or failed. Fixed in this change.

**G2 — Missing template was a silent skip (§8.4, §13).** `continue` dropped the notification with no record. Fixed: a permanent `missing_template` failure is reported.

**G3 — Quiet hours ignored the user's preference (§9.4).** The service always used `QuietHours.Default` and a null time zone. Fixed: the recipient's stored `quiet_hours_from` / `quiet_hours_to` apply for the category and channel; the platform default applies when the user has none.

**G4 — Every failure was retried until attempts ran out (§13).** `recipient_not_found` and invalid-address failures now classify as permanent and stop immediately. Fixed in `NotificationRules.IsPermanentFailure` and the dispatch loop.

**G5 — Approval notifications are not produced.** `approval.requested` templates exist, and `PostgresApprovalService` publishes `platform.approval.requested.v1`. No handler consumes it, so no approval notification is created. **Not fixed.** The published payload (`ApprovalEventPayload`) carries the instance, record type, record id, amount and currency. It does not carry the approver ids — they live in `platform.approval_steps.approver_ids` — and the `approval.requested` template requires `{{recordNumber}}`, which the payload does not include. Implementing this handler needs a confirmed contract decision (add payload fields, or read approvers and record number from the approval store).

**G6 — `file.available` has a template and no producer (§18).** No `file.available` event is published anywhere in the repository. The audit decision is: the template stays inactive in practice until the file module owner confirms the event. No handler was written, because the plan forbids inventing a source event.

**G7 — Push is not implemented (§10.3).** There is no device-registration table, no push-token table, no `DeviceRegistry` and no push provider. The channel enum value `push` exists in the schema only. Push is `NOT_OPERATIONAL`.

**G8 — WhatsApp.** Enum value only. Deferred by the plan (§10.4). No work done.

**G9 — Digest scheduling is not implemented (§14).** `DigestKey` and `digest_mode` exist. No scheduler, no digest job, no grouping. Needs the approved digest rules (eligibility, timezone, exclusions) before code.

**G10 — No database-backed notification integration tests (§23.2).** The suite has pure unit tests only. The Postgres service is not covered by an integration test in this repository.

**G11 — Chat/inbox delivery has no pagination issue, but `hasMore` uses `items.Count >= size`**, which reports a full last page as "more" when it is exactly the page size. Minor; left unchanged.

## 4. Changes made in this branch

Files changed:

1. `Platform.Core/Application/Notifications/NotificationPorts.cs`
   - Added `NotificationOutcome`, `NotificationFailure`, `NotificationResult`.
   - `INotificationSender.EnqueueAsync` now returns `Task<NotificationResult>`.
2. `Platform.Core/Domain/Notifications/NotificationRules.cs`
   - Added `IsPermanentFailure` with the terminal failure classes.
3. `Platform.Infrastructure/Notifications/PostgresNotificationService.cs`
   - `EnqueueAsync` returns a classified result and no longer throws on bad input or missing parameters.
   - Per-recipient preferences now carry quiet hours; email quiet-hours scheduling uses them.
   - `InsertEmailDeliveryAsync` reports suppression back to the caller.
   - Dispatch stops retrying permanent provider failures.
4. `Platform.Infrastructure/Identity/SensitivePermissionGrantedNotificationHandler.cs`
   - Throws on a transient enqueue failure so the outbox retries.
   - Logs a permanent failure once and does not retry it.
5. `Platform.Domain.Tests/Notifications/NotificationRulesTests.cs`
   - Added tests for failure classification and result semantics.

No schema migration was added. No table, column or index changed. The audit found no missing column for this scope, so the migration approval gate (§21.1) was not used.

## 5. Test results

- `dotnet build backend/Construction.sln` — succeeded, 0 warnings, 0 errors.
- `dotnet test Platform.Domain.Tests`, filter `Notifications|SensitiveGrantNotificationHandler` — 35 passed, 0 failed, 0 skipped.
- `dotnet test Platform.Integration.Tests`, filter `PostgresNotificationServiceTests` — 5 passed, 0 failed, 0 skipped, against PostgreSQL 18 in Docker (`bonyan-postgres`), with the real migrations applied.

The five database tests (`backend/tests/Modules/Platform/Platform.Integration.Tests/Notifications/PostgresNotificationServiceTests.cs`):

| Test | Proves |
|---|---|
| N01 | The recipient's stored quiet hours hold normal email, and `next_attempt_at` moves past the window |
| N02 | High priority bypasses quiet hours |
| N03 | A missing template is a permanent `missing_template` failure and creates no notification row |
| N04 | Replaying the same intent creates one notification; the second call returns `Duplicate` |
| N05 | The `app` role under RLS sees the tenant's notifications and none of another tenant's |

Not run: provider tests (no credentials), push tests (no infrastructure).

## 6. Remaining decisions needed before the next phase

From plan §27, the following are still open and block Phases 3–6:

1. Approval notification contract: payload fields or approver lookup (G5).
2. `file.available` source event and secure reference (G6).
3. Push provider, credentials and token lifecycle (G7).
4. Digest eligibility, timezone and exclusion rules (G9).
5. Retention durations (§16).
6. SLO and alert thresholds (§20.5).
7. Collapse/update behavior of repeated notifications (§12.4).

## 7. Open decisions and recommended options

| # | Decision | Recommended option | Reason |
|---|---|---|---|
| D1 | Approval notification contract (G5) | Extend `ApprovalEventPayload` with `RecordNumber` and the approver ids, and keep the payload as the only source | One producer, one payload. No extra query per notification. Needs D1 approval because the payload crosses modules |
| D2 | `file.available` (G6) | Keep the template inactive; no handler until the file module publishes the event | Do not invent a source event. The template stays seeded and harmless |
| D3 | Push channel (G7) | Ship in-app and email first; mark push `NOT_OPERATIONAL` | There is no device or token infrastructure. Building it now is a separate ticket |
| D4 | Digest rules (G9) | Daily digest at 07:00 tenant local time, excluding `approval` and `security` categories | Matches the mandatory policy. Mandatory items must stay immediate |
| D5 | Collapse of repeated notifications (§12.4) | Keep the current behaviour: collapse into one unread item with a counter inside a 24-hour window | Already implemented and tested. A new row per event would flood the inbox |
| D6 | Retention (§16) | 90 days for read notifications, 180 days for delivery rows, 24 months for archived items | Common audit window. Needs the owner's sign-off, not a guess in code |
| D7 | SLO (§20.5) | Adopt the plan's proposed targets as internal goals, not contractual SLOs, after the first measurement | No measurement exists yet. A target without data is a guess |

## 8. Cost and Cash events available for Phase 4

Verified in code, not in documentation:

| Module | Event type | Published from | Usable now |
|---|---|---|---|
| Cost | `cost.budget.approved.v1` | `ApprovalOutcomeConsumer` → `BudgetEventPublisher` | Yes |
| Cost | `cost.budget.revised.v1` | `ApprovalOutcomeConsumer` → `BudgetEventPublisher` | Yes |
| Cash | `cash.forecast.refreshed.v1` | `CashForecastService` | Yes |
| Cash | `cash.shortfall.detected.v1` | `CashForecastService` | Yes |

Events named in the plan but **not** present in code: budget threshold exceeded, budget overrun warning, earned value snapshot created, receivable received, payable paid, payable due/overdue. These need a producer before any handler is written.

None of the four live events carries a recipient list. Each handler must resolve recipients from the tenant, project and role model, so decision D1 (recipient contract) is a prerequisite for Phase 4 as well.

## 9. Phase 3 and 4 implementation (decisions D1–D7 approved)

D1 to D7 are approved. D1 (approval contract), D2-owned Cost and Cash links are implemented. D3 (push) and D4 (digest) are recorded as deferred, not built.

### Approval notifications

- `CreateApprovalRequestRequest` gained an optional `RecordNumber`. When absent, the record id is used, so a template never fails on a missing number.
- `ApprovalRequestedEventV1` (`platform.approval.requested.v1`) is now a typed payload with `RecordNumber`, `ApproverIds` and `RequesterId`, and it is registered with the outbox dispatcher.
- `ApprovalOutcomeEvent` gained optional `RecordNumber` and `RequesterId` (additive; existing consumers unaffected).
- `ApprovalRequestedNotificationHandler` notifies every approver. `ApprovalDecisionNotificationHandler` notifies the requester with `approval.approved` or `approval.rejected`.

### Cost and Cash

- New `INotificationAudienceResolver` port and `PostgresNotificationAudienceResolver`. It returns the tenant's active users who hold a permission through a role, inside the assignment window. One query for the whole audience.
- Cost: `BudgetApprovedNotificationHandler` and `BudgetRevisedNotificationHandler` notify holders of `cost.budget.view`.
- Cash: `ForecastRefreshedNotificationHandler` and `ShortfallDetectedNotificationHandler` notify holders of `cash.forecast.view`. A shortfall intent is high priority, so quiet hours do not hold it.
- Handlers live in the owning module. Platform owns delivery only.

### Templates

Migration `20261213120000_AddApprovalCostAndCashNotificationTemplates` seeds six keys in `ar` and `en`: `approval.approved`, `approval.rejected`, `cost.budget_approved`, `cost.budget_revised`, `cash.forecast_refreshed`, `cash.shortfall_detected`. Every placeholder is a parameter the handler always supplies. The migration has a `Down` that deletes the rows.

### Tests added

- Approval handlers: 5 unit tests.
- Cost budget handlers: 3 unit tests.
- Cash forecast handlers: 2 unit tests.
- PostgreSQL: templates exist in both locales and render with the handler parameters; the audience resolver returns only the active user holding the permission in that tenant (T01, T02).

### Follow-up tasks (not started, no invented events)

1. Cost: budget threshold exceeded, overrun warning, earned value snapshot created.
2. Cash: receivable received, payable paid, payable due/overdue.
3. Push channel: device registration, token lifecycle, provider.
4. Digest job at 07:00 tenant local time, excluding `approval` and `security` (D4 approved, scheduled for a separate PR because no scheduler exists for digests).
5. D6 retention policy as documentation only; no purge job.
6. D7 SLOs as internal goals after measurement.

## 10. Status

PLT-209 is **not complete**. Part 1 of the plan (§22.1) is partially delivered: the notification foundation is stronger and safer, but Phase 3 (Platform and Identity integrations) cannot close without G5 and G6, and Phases 5–7 need D4 and D3 contracts plus provider decisions.
