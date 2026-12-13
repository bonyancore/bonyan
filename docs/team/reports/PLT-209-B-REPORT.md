# PLT-209-B — Daily Digest and Platform Event Notifications

**Date:** 2026-12-13
**Branch:** `feat/plt-209b-notification-digest` (rebased onto `main` after #121 merged PLT-209-A)
**Owner:** D2 — Platform Services
**Status:** Implemented. PR #122.

The handlers use `NotificationEnqueueSupport` and the result types that PLT-209-A added.
PLT-209-A is on `main` (#121), so the branch now sits on `main`.

**Build fix after #118.** PR #118 removed the `Platform.Core` project reference from
`Cash.Infrastructure` and added an exact architecture baseline. That reference is what
`CashNotificationHandlers` needs, so `main` did not build. This branch restores the reference
and adds `Cash.Infrastructure -> Platform.Core` to the baseline (`ModuleDependencyTests`), the
same way `Cost.Infrastructure -> Platform.Core` is already recorded there.

---

## 1. Daily digest (decision D4)

| Item | Value |
|---|---|
| Job | `platform_notification_digest` |
| Cron | `0 7 * * *` |
| Time zone | The tenant's own zone. `CronSchedule.IsDue` already evaluates it per tenant |
| Once per window | `JobRunner` records one run per (tenant, job, window) with BR-PLT-140 |
| Template | `digest.daily` (ar/en), parameter `count` and `date` |

What is counted:

- Notifications of the recipient that are unread and not archived.
- Created in the last 24 hours.
- The recipient's own preference row for that category and channel has `digest_mode = 'daily'` and is enabled.
- Category is not `approval` or `security`.
- Priority is not `high` or `urgent`.

Idempotency, two layers:

1. The intent id is `SHA256("digest:{user}:{date}")`, so the unique constraint
   `(tenant_id, intent_id, recipient_id)` holds one digest per user per day.
2. The service checks the same key before it enqueues, so a second run returns 0 instead of a
   duplicate attempt. A concurrent worker still loses at the constraint.

Not done: the digest does not track which notification was included in which digest. The window
is time-based. A tracking table needs a demonstrated requirement first (plan §21).

## 2. Platform and Identity notifications

Handlers and templates for the three events that exist in code:

| Event | Recipients | Template | Priority |
|---|---|---|---|
| `platform.user.invited.v1` | The invited user id from the payload | `platform.user_invited` | normal |
| `platform.tenant.plan_changed.v1` | Tenant users holding `platform.tenant.view_settings` | `platform.tenant_plan_changed` | high |
| `platform.entitlement.changed.v1` | Tenant users holding `platform.tenant.view_settings` | `platform.entitlement_changed` | normal |

`user.invited` and `plan_changed` were not registered with the outbox dispatcher. They are
registered now, otherwise the payload could not be deserialized.

Follow-up for D1: `user_suspended`, `tenant_provisioned` and `tenant_suspended` have no producer
in the code. No handler and no event was invented.

## 3. Schema

One additive migration: `20261213180000_AddDigestAndIdentityNotificationTemplates`. It seeds
four template codes in Arabic and English. No table, column or index changed. `Down` deletes
the eight rows.

## 4. Tests

| Suite | Result |
|---|---|
| Build (solution, `-warnaserror`) after the rebase | Build succeeded, 0 errors |
| `Architecture.Tests` after the rebase | 38 passed |
| `DigestAndIdentityNotificationTests` (unit) | 12 passed |
| `NotificationDigestPostgresTests` (PostgreSQL) | 2 passed |
| Notification suites in `Platform.Integration.Tests` | 9 passed |
| `Platform.Integration.Tests` full | 41 passed, 1 failed |
| `Platform.Domain.Tests` full | 538 passed, 5 failed |

The failures are not from this change:

- `DeadLetterServicePostgresTests.ListAsync_FilterByResolutionOpen_ReturnsOnlyOpenRows` fails the
  same way on the PLT-209-A branch. It is a pre-existing failure.
- `LivePostgreSqlRbacTests.PostgresApproverDirectory_ResolvesActiveRoleHoldersOnly` passes when
  run alone and fails only in the full run. Ordering or resource issue.
- The three `LivePostgreSqlAuditRemediationTests` and
  `LivePostgreSqlPermissionCodeFormatTests` need a provisioned database (`cc_migrator` ownership,
  `app` grants, seeded permission codes). They failed the same way before this branch.

## 5. Remaining work

1. Digest tracking table if the product needs "included in digest" state.
2. Push channel stays `NOT_OPERATIONAL`.
3. D1 producer for suspension and provisioning events.
4. Retention (D6) and SLOs (D7) stay documented policies.
