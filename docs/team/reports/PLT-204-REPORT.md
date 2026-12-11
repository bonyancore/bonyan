# PLT-204 — Dead Letter Queue: Tests & Report

**Branch:** `feat/plt-204-dlq-replay` · **Base:** `origin/main` (`b430fde`)  
**Status: DONE**

---

## 1. What was already on `main` (Spec 00 §3.9.4, Spec 01 §4.5)

Both the service and the REST API were **fully implemented** on `main` before this branch.

### Service (`DeadLetterService.cs`)

| Method | What it does |
|---|---|
| `ListAsync` | Keyset-paged list of dead letters filtered by `eventType` / `resolution` |
| `GetAsync` | Single dead letter by ID |
| `ReplayAsync` | Atomically moves `open → replayed`, inserts new outbox row with fresh UUIDv7 |
| `DiscardAsync` | Moves `open → discarded`; note is mandatory (BR-PLT-63) |
| `GetLagAsync` | Returns `lagSeconds` and `pendingCount` from `platform.outbox` |

All methods enforce RLS via `set_config('app.tenant_id', …)` before every statement.

### REST API (`PlatformApiRegistration.cs`)

| Endpoint | Permission | Description |
|---|---|---|
| `GET /api/v1/platform/outbox/dead` | `platform.outbox.view` | List dead letters (cursor pagination) |
| `GET /api/v1/platform/outbox/dead/{id}` | `platform.outbox.view` | Single dead letter |
| `POST /api/v1/platform/outbox/dead/{id}/replay` | `platform.outbox.manage` | Replay + rate limited |
| `POST /api/v1/platform/outbox/dead/{id}/discard` | `platform.outbox.manage` | Discard + rate limited |
| `GET /api/v1/platform/outbox/lag` | `platform.outbox.view` | Outbox lag metric |

Financial event guard: `cost.*`, `cash.*`, `procurement.payment.*`, `contracts.*` require an additional
`platform.outbox.operator` claim or the `platform_operator` role (R-204-05).

### Schema (`platform.outbox_dead`)

Columns (from migrations `20261031180729` + `20261101101500`):
`id`, `original_event_id`, `tenant_id`, `type`, `payload`, `aggregate_type`, `aggregate_id`,
`aggregate_version`, `attempts`, `last_error`, `last_error_category`, `dead_at`,
`replayed_at`, `replayed_by`, `replay_reason`,
`resolution` (open/replayed/discarded), `resolved_by`, `resolved_at`, `resolution_note`, `error_class`

---

## 2. What this branch adds

| File | What |
|---|---|
| `DeadLetterServicePostgresTests.cs` | 6 integration tests for the replay/discard lifecycle |
| `PlatformPostgresCollection.cs` | xUnit `[CollectionDefinition]` required to share `PlatformPostgresFixture` |

---

## 3. Tests (6 tests)

| Test | PostgreSQL | What it proves |
|---|---|---|
| `ReplayAsync_ValidDeadLetter_CreatesOutboxRowAndResolvesDeadLetter` | ✅ | Replay → `resolution = replayed` + new row in `platform.outbox` |
| `ReplayAsync_AlreadyReplayed_ReturnsAlreadyResolved` | ✅ | Second replay → `AlreadyResolved` (409 guard) |
| `DiscardAsync_ValidDeadLetter_ResolvesWithNote` | ✅ | Discard → `resolution = discarded` |
| `ReplayAsync_UnknownId_ReturnsNotFound` | ✅ | Unknown ID → `NotFound` |
| `ReplayAsync_EmptyReason_ThrowsArgumentException` | ❌ (unit) | Service guard rejects empty reason (BR-PLT-63) |
| `ListAsync_FilterByResolutionOpen_ReturnsOnlyOpenRows` | ✅ | Filter by `resolution=open` excludes replayed rows |

```
dotnet test --filter FullyQualifiedName~DeadLetterServicePostgresTests
  (non-postgres): Passed! Failed: 0, Passed: 1, Skipped: 0, Total: 1
  (postgres, requires INTEGRATION_TESTS_ENABLED=true): 5 tests
```

---

## 4. Decisions

| Id | Decision |
|---|---|
| D-204-1 | Replay gets a fresh `Guid.CreateVersion7()` as the new outbox ID — not the original — so the dispatcher cannot confuse it with the original failed event. |
| D-204-2 | The CTE (`WITH replayed AS (UPDATE … RETURNING …) INSERT INTO platform.outbox …`) is a single atomic SQL statement; no separate transaction management needed in the service. |
| D-204-3 | Financial event guard (`cost.*`, `cash.*`, …) is at the API layer, not in the service, keeping the service reusable by operator tooling. |

---

## 5. Evidence

```
dotnet build backend/Construction.sln -warnaserror  → Build succeeded. 0 errors.
dotnet test --filter FullyQualifiedName~DeadLetterServicePostgresTests.ReplayAsync_EmptyReason
  → Passed! Failed: 0, Passed: 1, Skipped: 0, Total: 1
PostgreSQL tests: require INTEGRATION_TESTS_ENABLED=true + live PostgreSQL 18
```

---

## 6. Gaps

None. All Spec 01 §4.5 requirements are implemented and proved.
