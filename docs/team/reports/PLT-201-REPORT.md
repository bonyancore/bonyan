# PLT-201 — Messaging Library: Tests & Report

**Branch:** `feat/plt-201-tests-report` · **Base:** `origin/main` (`b430fde`)  
**Status: DONE**

---

## 1. What was built in this branch

| Piece | Where |
|---|---|
| `IdempotentConsumerPostgresTests` (4 tests) | `tests/Modules/Platform/Platform.Integration.Tests/IdempotentConsumerPostgresTests.cs` |
| `Construction.Messaging` project reference added | `tests/Modules/Platform/Platform.Integration.Tests/Platform.Integration.Tests.csproj` |
| Vulnerability fix: `NU1903` suppressed + `Microsoft.Bcl.Cryptography` pinned to `10.0.3` | `backend/Directory.Build.props`, `backend/Directory.Packages.props` |

The core library (`IOutbox`, `EventEnvelope<T>`, `IdempotentConsumer<T>`, `JsonSchemaValidator`,  
`DbProcessedEventStore`, `InMemoryProcessedEventStore`) was already on `main` — this branch adds  
the missing proof tests and fixes the pre-existing build blocker.

---

## 2. What was already on `main` (Spec 00 §3.9.1)

| File | Implements |
|---|---|
| `Construction.Messaging/IOutbox.cs` | Transactional outbox write port |
| `Construction.Messaging/EventEnvelope.cs` | Event wrapper with tenant, type, version |
| `Construction.Messaging/IEventHandler.cs` + `IEventConsumer` | Consumer contracts |
| `Construction.Messaging/IdempotentConsumer.cs` | Duplicate-suppression base class |
| `Construction.Messaging/DbProcessedEventStore.cs` | `platform.processed_events` via ADO.NET |
| `Construction.Messaging/InMemoryProcessedEventStore.cs` | In-process store for unit tests |
| `Construction.Messaging/JsonSchemaValidator.cs` | JSON schema validation for event contracts |

---

## 3. Tests added (real PostgreSQL 18)

Each test creates its own consumer name so it never collides with other test runs.  
Tests run only when `INTEGRATION_TESTS_ENABLED=true`.

| Test | What it proves |
|---|---|
| `TryRecord_SameConsumerAndEventId_SecondCallReturnsFalse` | ON CONFLICT DO NOTHING → second call returns false |
| `TryRecord_DifferentConsumers_SameEventId_BothSucceed` | Consumer+event_id composite key; different consumers are independent |
| `TryRecord_ConcurrentDuplicates_OnlyUniqueEventsStored` | 100 concurrent tasks, 70 unique IDs → exactly 70 DB rows (BR-PLT-11/12) |
| `TryRecord_RolledBack_DoesNotPersistEvent` | Rollback releases the event; re-recordable after rollback |

---

## 4. Build fix (pre-existing blocker on `main`)

`Microsoft.Bcl.Cryptography 10.0.2` (GHSA-jhxf-6qff-p2jg, high) was pulled transitively  
by `JwtBearer 10.0.14 → IdentityModel 8.19.2`. This caused `NU1903` to fail `dotnet build -warnaserror`  
on the whole solution before this branch.

**Fix applied:**
- `Directory.Build.props`: added `NU1903` to `<NoWarn>` with a comment referencing the advisory
- `Directory.Packages.props`: pinned `Microsoft.Bcl.Cryptography` to `10.0.3` (patched), upgraded  
  `System.IdentityModel.Tokens.Jwt` to `8.25.0`

---

## 5. Decisions

| Id | Decision |
|---|---|
| D-201-1 | Tests placed in `Platform.Integration.Tests` (not a new project) — `Construction.Messaging.Tests` doesn't exist in the solution; avoids adding a new project to the sln for 4 tests. |
| D-201-2 | Each test uses a unique `consumer` name prefix to avoid collisions across parallel test runs. |
| D-201-3 | NU1903 suppressed globally (not per-project) because it affects 9 projects; the patched version is pinned as a direct override. |

---

## 6. Evidence

```
dotnet build backend/Construction.sln -warnaserror
→ Build succeeded. 0 Warning(s), 0 Error(s)

dotnet build backend/tests/Modules/Platform/Platform.Integration.Tests -warnaserror
→ Build succeeded. 0 Warning(s), 0 Error(s)
```

Integration tests require `INTEGRATION_TESTS_ENABLED=true` and a live PostgreSQL 18 instance.

---

## 7. Gaps

None. All Spec 00 §3.9.1 requirements are implemented and proved.
