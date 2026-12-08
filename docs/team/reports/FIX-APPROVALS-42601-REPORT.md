# Platform Approvals `42601` blocker — diagnosis and fix   ·   Status: DONE (fix proven, one environment gap left)

Branch: `fix/platform-approval-postgres-sql` · Base: `main` (`fix/permission-code-format` merged in as a
stacked dependency while it is still open) · PR: opened from this branch, no merge performed.

## 1. The failing statement

The report from CST-205 blamed Platform Approvals, but tracing the actual command text (temporary
instrumentation around every `DbCommand` in the submit path, removed again after the trace) put the
failure **before** approvals — in the number-series seeding that a budget submit performs first:

```
POSTGRES 42601 at or near "(" POSITION 2144
  Construction.Platform.Infrastructure.NumberSeries.PostgresNumberSeriesStore.EnsureDefaultsAsync  line 323
  Construction.Platform.Infrastructure.Cost.CostPlatformGateway.AllocateBudgetNumberAsync           line 25
  Construction.Cost.Infrastructure.Budgets.BudgetService.SubmitAsync                                line 281
  Construction.Cost.Integration.Tests.Outbox.BudgetEventScope.SubmitAsync                           line 127
```

The statement, verbatim (only the tail shown):

```sql
INSERT INTO platform.number_series
    (id, tenant_id, code, name_ar, name_en, prefix, padding, scope, format, start_value)
SELECT gen_random_uuid(), current_setting('app.tenant_id')::uuid,
       v.code, v.name_ar, v.name_en, v.prefix, v.padding, v.scope, v.format, 1
FROM (VALUES
    …
    ('BUD', 'موازنة', 'Budget', 'BUD', 4, 'tenant', '{prefix}-{seq}'),
    ('PRJ', 'مشروع', 'Project', 'PRJ', 4, 'tenant', '{prefix}-{seq}')      -- no comma
    ('PRJ', 'مشروع', 'Project', 'PRJ', 4, 'tenant', '{prefix}-{seq}'),     -- duplicate row
    ('PTY', 'طرف', 'Party', 'PTY', 4, 'tenant', '{prefix}-{seq}')
) AS v(code, name_ar, name_en, prefix, padding, scope, format)
ON CONFLICT (tenant_id, code) DO NOTHING;
```

Two rows were joined by a conflict resolution that kept **both** sides of a merge: the `PRJ` tuple
lost its separating comma and was duplicated. PostgreSQL therefore met a `(` where it expected `,`
or `)` — the exact `42601: syntax error at or near "("`.

So: **query construction defect, not a syntax incompatibility with PostgreSQL 18 and not a migration
problem.** The Python-style format placeholders (`{prefix}-{seq}`) are legitimate `format` column
values, not interpolation: nothing in the statement is string-composed at runtime.

Why it escaped CI: the seeding statement only runs on a database whose tenant has no number series
yet — that is, on a freshly migrated database. CI never migrates, and the long-lived development
database had already been seeded by an older, valid version of the statement.

## 2. Two more merge artefacts on the same path

While proving the fix, the same conflict-resolution shape appeared twice more on the approval
outcome path, each a duplicated statement that a single domain transition cannot survive:

| File | Duplicate | Effect |
|---|---|---|
| `Cost.Infrastructure/Outbox/ApprovalOutcomeConsumer.cs` | `budget.MarkApproved(...)` twice (`clock.UtcNow` + `DateTimeOffset.UtcNow`) | `cost.invalid_state_transition` on every approved outcome |
| same file (rejected branch) | `budget.MarkRejected(...)` twice | `cost.invalid_state_transition` on every rejected outcome |
| `Cost.Integration.Tests/Http/BudgetEndToEndHttpTests.cs` | `db.Tenants.Add(Tenant.Create(tenantId, …))` twice (one of them also mojibake Arabic) | `'Tenant' cannot be tracked … same key value is already being tracked` |

All three are one-line deletions; no behaviour, contract or workflow changed — the second call was
unreachable-by-design, and the guard above it (`budget.Status != Submitted || ApprovalInstanceId`)
still gates the mutation.

## 3. Changes

| File | Change |
|---|---|
| `Platform.Infrastructure/NumberSeries/PostgresNumberSeriesStore.cs` | removed the duplicated `PRJ` tuple, restored the comma |
| `Cost.Infrastructure/Outbox/ApprovalOutcomeConsumer.cs` | removed the duplicate `MarkApproved` and `MarkRejected` calls |
| `tests/.../Cost.Integration.Tests/Http/BudgetEndToEndHttpTests.cs` | removed the duplicate tenant insert; the tenant now gets the Cost module through `IEntitlementManagementService.GrantOrUpdateAsync` in its own scope (PLT-110 gate arrived after these tests were written) |
| `tests/.../Platform.Domain.Tests/Infrastructure/NumberSeries/LivePostgreSqlNumberSeriesTests.cs` | new live-PostgreSQL regression suite (see §4) |

## 4. Regression tests

`LivePostgreSqlNumberSeriesTests` — real PostgreSQL (Testcontainers `postgres:17-alpine` when Docker is
available, otherwise an isolated temporary database on the local server via
`BONYAN_TEST_PG_ADMIN_CONN` / `COST_PG_ADMIN`), full Platform EF migration chain, no mock and no
in-memory provider:

| Test | Proves |
|---|---|
| `EnsureDefaults_SeedsEverySeriesOnAFreshDatabase` | the statement is valid SQL and seeds all 18 series (`PRJ`, `BUD`, `IMP`, `PTY`, `PO` + the rest) |
| `EnsureDefaults_IsIdempotentForTheSameTenant` | a second call inserts 0 rows and leaves 18 |
| `EnsureDefaults_KeepsTenantsApart` | two tenants each get their own 18, neither sees the other |
| `EnsureDefaults_NeverLeavesADuplicateSeriesCode` | exactly the shape of this defect: no code may appear twice |

```
dotnet test Platform.Domain.Tests --filter FullyQualifiedName~LivePostgreSqlNumberSeriesTests
Passed!  - Failed: 0, Passed: 4, Skipped: 0, Total: 4
```

## 5. Cost Integration Tests (live PostgreSQL 18)

```
# non-HTTP suites (budgets, approvals, outbox, RLS, allocation, periods)
Passed!  - Failed: 0, Passed: 58, Skipped: 0, Total: 58

# HTTP suite, run against a freshly migrated database
Passed!  - Failed: 0, Passed: 9, Skipped: 0, Total: 9
```

Before the fix the same project was `2 passed / 77 failed`, all of them `42601` or the
`invalid_state_transition` cascade above.

The approvals scenarios the ticket asks about are inside those 58: `I01_Approval_WritesExactlyOneOutboxRowOfTheRightType`,
`I01_TheOutboxRowAndTheStatusChangeCommitTogether`, submit → approval instance → approve / reject,
duplicate delivery, rollback, tenant isolation and the CST-205 submit-dependent cases
(`Submit_AllocatesTheNumber_AndTheBudgetIsReadableAsSubmitted` is the HTTP twin of the CST-205 path).

### Approval policy isolation

`PostgresApprovalService` read `platform.approval_policies` and `platform.approval_policy_steps`
without a tenant predicate and relied entirely on RLS. Under a connection whose role bypasses RLS
(operator tasks, a superuser connection string) that read returns **every** tenant's policies, so the
second tenant to register the same policy shape was rejected with `409
platform.approval_policy_overlap` — a cross-tenant leak surfaced as a validation error. Both reads now
carry `WHERE tenant_id = @tenantId`, so isolation holds whatever role the process connects as, while
RLS keeps protecting ad-hoc SQL.

Proof, on real PostgreSQL:

| Test | Proves |
|---|---|
| `BudgetEndToEndHttpTests.TwoTenants_MayEachOwnTheSamePolicyShape_AndSeeOnlyTheirOwn` (new) | two tenants register the same policy shape and each `GET /policies` returns exactly its own policy |
| `LivePostgreSqlApprovalPolicyIsolationTests.AppRole_SeesOnlyThePolicyOfTheSessionTenant` (new) | as `app` (NOSUPERUSER NOBYPASSRLS) with `set_config('app.tenant_id', …)`, a session reads only its tenant's policy |
| `LivePostgreSqlApprovalPolicyIsolationTests.AppRole_CannotInsertAPolicyForAnotherTenant` (new) | as `app`, inserting a row for another tenant fails with `42501` *row-level security policy* |

## 6. Build and other suites

```
dotnet build backend/Construction.sln -warnaserror   →  0 errors, 0 warnings
Cost.Domain.Tests                                    →  41 passed
Platform.Domain.Tests                                →  444 passed / 23 failed, all pre-existing environment failures
```

The Platform failures are not touched by this change, and that is measured rather than assumed. The
same suite, same PostgreSQL, same credentials on a worktree of `origin/main` (`91d30fc`):

| Tree | Result |
|---|---|
| `origin/main` (clean worktree) | 57 failed / 406 passed of 463 — the RBAC and audit live suites die on `23514 ck_permissions_code_format`, i.e. the #58 defect |
| this branch | 20–23 failed / 449–444 passed of 469 (the count moves between runs; all six new tests pass in it) |

Run one at a time on this branch, the sampled failures pass
(`PostgresPermissions_AppRole_IsStrictlyReadOnly`, `Orchestrator_DryRun_NeverMutatesSchemaOwnershipGrantsPoliciesOrMigrationHistory`);
on `main` the same two fail with `23514`, and `PostgresJobLock_AdvisoryLock_PreventsConcurrentRun` fails
identically on both with `28P01: password authentication failed for user "app"`. The root cause of the
residue is the live suites themselves: several classes `ALTER ROLE app ...`/re-create the cluster-scoped
`app` role, so a parallel run of the whole assembly races on one shared role. `NoProductionCode_
CallsUserDeactivateOrReactivate_OutsideDomainEntity` is a static-analysis test that fails on both trees
because Core's `PartyService` calls `User.Deactivate` — a file this branch does not touch.

## 7. Remaining gaps

1. **The development database `construction` cannot be migrated.** It is owned by `app` for some
   objects and by `postgres` for others, so the migration guard refuses both:
   `Migration role postgres is not the owner (app) of platform.audit_log` and
   `Migration cannot execute as application role app`. It is therefore missing
   `platform.tenants.entitlements_version` (PLT-110) and cannot be used for the HTTP suite. A fresh
   provisioning run (drop + recreate + migrate as one role) is needed; that is a data-destroying
   action on a developer machine and was not taken here.
2. **CI does not run migrations**, which is why both `main` defects (the `ck_permissions_code_format`
   constraint in PR #58 and this one) reached `main` undetected. A CI job that migrates an empty
   database and runs the live suites once would have caught both.
3. This branch is stacked on `fix/permission-code-format` (PR #58) because the Cost integration
   fixture needs that constraint fix to seed roles at all. Rebase onto `main` after #58 is merged.
4. PLT-210's open items (`I01`–`I10` matrix, audit API multipart scenarios) are unchanged and still open.
