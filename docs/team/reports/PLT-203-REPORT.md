# PLT-203 — Job Runner Timeout Tests & Report

**Branch:** `feat/plt-203-job-timeout-tests` · **Base:** `origin/main` (`b430fde`)  
**Status: DONE**

---

## 1. What was already on `main`

The timeout implementation was **already complete** in `JobRunner.cs`:

```csharp
using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
if (job.Timeout > TimeSpan.Zero)
{
    timeoutCts.CancelAfter(job.Timeout);
}
// ...
catch (OperationCanceledException) when (
    timeoutCts.IsCancellationRequested && !cancellationToken.IsCancellationRequested)
{
    run.Status = JobRunStatus.TimedOut;
    run.ErrorCode = "platform.job_timed_out";
}
```

| File | What it does |
|---|---|
| `JobRunner.cs` | Executes a job with a linked `CancellationTokenSource`; timeout fires via `CancelAfter`. |
| `JobSchedulerHostedService.cs` | Polls tenants every 30s and calls `runner.TryRunScheduledAsync`. |
| `PostgresJobRunStore.cs` | Persists `job_runs` rows with `status`, `error_code`, `finished_at`. |
| `IJob.cs` | Interface — `Timeout TimeSpan` property drives the per-job limit. |

This branch adds the **missing proof tests** only.

---

## 2. Tests added (`JobRunnerTimeoutTests.cs`)

All 6 tests use in-memory stores — no live PostgreSQL required (timeout is pure orchestration logic).

| Test | What it proves |
|---|---|
| `RunAsync_CompletesBeforeTimeout_StatusIsSucceeded` | Fast job (10 ms) with 5 s timeout → `Succeeded`, no `ErrorCode` |
| `RunAsync_ExceedsTimeout_StatusIsTimedOut` | Slow job (10 s) with 100 ms timeout → `TimedOut`, code `platform.job_timed_out` |
| `RunAsync_HostStopping_StatusIsFailedNotTimedOut` | Host `CancellationToken` cancelled → `OperationCanceledException` propagated, NOT `TimedOut` |
| `RunAsync_TimeoutZero_NoTimeoutApplied_Succeeds` | `Timeout = Zero` → no `CancelAfter` called → job completes normally |
| `RunAsync_TimedOut_FinishedAtIsSet` | `FinishedAt` is populated on timeout |
| `RunAsync_TimedOut_RunPersistedInStore` | In-memory store row has `TimedOut` status after `RunAsync` returns |

```
Passed! — Failed: 0, Passed: 6, Skipped: 0, Total: 6
```

---

## 3. Decisions

| Id | Decision |
|---|---|
| D-203-1 | Tests use `InMemoryJobRunStore` + `InMemoryJobLock` — timeout logic lives entirely in `JobRunner`, not in persistence; in-memory stores are sufficient and faster. |
| D-203-2 | Host-stop test (`T3`) asserts that `OperationCanceledException` propagates rather than being swallowed — this distinguishes a clean shutdown from a timeout in monitoring. |
| D-203-3 | No migration needed: `job_runs` already has `status` and `error_code` columns; `TimedOut` is a status value, not a new column. |

---

## 4. Evidence

```
dotnet build backend/Construction.sln -warnaserror  → 0 errors
dotnet test --filter FullyQualifiedName~JobRunnerTimeoutTests
→ Passed! Failed: 0, Passed: 6, Skipped: 0, Total: 6, Duration: 859 ms
```

---

## 5. Gaps

None. All timeout scenarios from Spec 00 §3.9.3 are proved.
