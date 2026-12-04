# CST-201 gap closure — field-level amounts and reference validation   ·   Status: DONE

Branch: `fix/cst-201-gaps` · Base: `origin/feat/cst-201-budget` @ `bcb4322` · PR: #46 (the CST-201 PR this closes gaps in)

## 1. What this closes

Two acceptance gaps remained open on the CST-201 branch. Both are now implemented and proven on live
PostgreSQL.

| Gap | Before | After |
|---|---|---|
| Field-level visibility of money | `cost.budget.view` returned every amount to every holder | a separate `cost.budget.view_amounts` permission decides; without it every money field is `null` and omitted from the JSON |
| Work package belongs to the budget's project | only "exists and is active" was checked | the work package must also belong to the budget's own project, otherwise the line stays `unverified` and submit fails |

## 2. Field-level amounts

**Permission.** `CostPermissions.BudgetViewAmounts = "cost.budget.view_amounts"`, registered in
`CostModule.Permissions` so the tenant provisioner grants it like every other code.

**Why a separate permission and not `FieldScope`.** The platform's `FieldScope` enum is
`All | Own` and is record-level (which rows a grant reaches), not field-level (which columns). Reusing
it for "may see money" would have overloaded a concept the RBAC tables already use for something
else, so a distinct permission code is the honest model.

**Where the hiding happens.** In the DTO and the mapper, not the UI:

- `BudgetDto.TotalAmount` and every money field on `BudgetLineDto` are `decimal?`.
- `BudgetMapper.ToDto(budget, includeAmounts)` sets them to `null` when the flag is false.
- The JSON serializer omits nulls, so the figure never appears in the response body at all.

**Null, not zero.** A zero would read as "this budget costs nothing". `null` reads as "not shown to
you", and a test asserts the value is null and is not `0m`.

**Where the decision is made.** `BudgetEndpoints` resolves it from the database-backed
`IAuthorizationContext` (never from a token claim) and fails closed: an unauthenticated caller, a
missing tenant claim, or an authorization lookup that throws all hide the amounts.

## 3. Reference validation

`IBudgetReferenceReader` now returns `WorkPackageProjects` alongside the id sets, and
`BudgetReferenceSnapshot.WorkPackageBelongsTo(workPackageId, projectId)` answers the combined
question. The Core implementation returns the work package's `ProjectId` from the same query that
already filtered on `Status == Active`, so there is no extra round trip.

`BudgetService.VerifyReferencesAsync` takes the budget's `ProjectId` and marks a line verified only
when **both** hold:

- the work package is active **and** belongs to the budget's project;
- the cost code is active **and** postable.

A line that fails either check stays `unverified`, and `Submit` then refuses with
`cost.reference_catalog_unavailable` (the fail-closed rule of plan §2.2).

## 4. Tests

New file: `backend/tests/Modules/Cost/Cost.Integration.Tests/Persistence/BudgetGapTests.cs` — 9 tests,
all live PostgreSQL.

| Test | Proves |
|---|---|
| `Amounts_AreOmitted_WhenTheCallerCannotViewAmounts` | every money field is null without the permission |
| `Structure_IsStillVisible_WhenAmountsAreHidden` | ids, status, version, currency and line references still come back |
| `Amounts_AreReturned_WhenTheCallerMayViewAmounts` | the permission restores the figures |
| `HiddenAmounts_AreNull_NotZero_SoTheyCannotBeMistakenForRealValues` | null ≠ 0 |
| `Line_IsVerified_WhenTheWorkPackageBelongsToTheBudgetProject` | the happy path still verifies |
| `Line_StaysUnverified_WhenTheWorkPackageBelongsToAnotherProject` | cross-project reference rejected |
| `Submit_IsRefused_WhenAWorkPackageBelongsToAnotherProject` | the gate holds at submit |
| `Line_StaysUnverified_WhenTheWorkPackageIsNotActive` | inactive work package rejected |
| `Line_StaysUnverified_WhenTheCostCodeIsNotPostable` | non-postable cost code rejected |

**Existing tests updated, not weakened.** The fixture now returns the project it seeds, and the
budget tests create their draft in that project instead of a random Guid. That is the correct data:
the previous random project meant the work package never belonged to the budget's project, which the
old code did not notice and the new code does. One HTTP test failed for exactly this reason and was
fixed by passing the real project, not by relaxing the rule.

| Suite | Before | After |
|---|---|---|
| `Cost.Domain.Tests` | 29 | 29 |
| `Cost.Integration.Tests` | 40 | **49** (+9) |
| Whole solution | 1,170 | **1,179** |

0 failed, 0 skipped in the Cost suites. The 8 skips in `Construction.Persistence.Tests` are
pre-existing and unrelated.

Reproduce:

```powershell
$env:INTEGRATION_TESTS_ENABLED="true"
$env:COST_PG_ADMIN="Host=127.0.0.1;Port=5432;Username=postgres;Password=postgres_dev"
dotnet build backend/Construction.sln -warnaserror
dotnet test backend/Construction.sln --no-build
```

## 5. Files changed

Own module:
- `Cost.Contracts/Permissions.cs` — `BudgetViewAmounts`
- `Cost.Contracts/Dtos/Budgets.cs` — money fields nullable
- `Cost.Core/Application/Budgets/BudgetMapper.cs` — `includeAmounts` projection
- `Cost.Core/Application/Budgets/IBudgetService.cs` — `GetAsync(id, includeAmounts, ct)`
- `Cost.Infrastructure/Budgets/BudgetService.cs` — amount flag + project-aware reference check
- `Cost.Api/BudgetEndpoints.cs` — resolves the permission, fails closed
- `Cost.Api/Cost.Api.csproj` — references `Platform.Core` for `IAuthorizationContext`
- `Cost.Module/CostModule.cs` — registers the new permission

**Review-flagged** (Core is another team's module; the change is the minimum the ticket needs):
- `Core.Contracts/BudgetReferenceReader.cs` — the snapshot carries `WorkPackageProjects` plus the
  `WorkPackageBelongsTo` helper. The port already existed for CST-201; this adds the project answer
  the ticket requires.
- `Core.Infrastructure/References/BudgetReferenceReader.cs` — returns `ProjectId` from the existing
  query.

Tests: `Cost.Integration.Tests/Persistence/BudgetGapTests.cs` (new), plus fixture/scope updates in
`CostPostgresFixture.cs`, `BudgetServiceTests.cs`, `ApprovalOutcomeTests.cs`,
`Http/BudgetEndToEndHttpTests.cs`.

No change to `Directory.Packages.props`, no new package, no other module touched.

## 6. Decisions

| Id | Decision | Alternative | Who confirms |
|---|---|---|---|
| D-201-11 | Amount visibility is a separate permission code, not a reuse of `FieldScope` (which is record-level `All`/`Own`) | overload `FieldScope` | architect |
| D-201-12 | Hidden amounts are `null` and omitted from JSON, never `0` | send `0` | architect |
| D-201-13 | The permission is resolved per request from `IAuthorizationContext` and fails closed on any error | read a token claim | architect |
| D-201-14 | A work package from another project is treated as missing (line stays `unverified`) rather than rejected at write time | reject the bulk save with 422 | architect |

## 7. Gaps

| Id | Gap | Impact |
|---|---|---|
| G-201-4 | The role matrix (Superintendent, Foreman, etc.) is not asserted end to end: the tests prove the permission gate, not that each system role is granted the right combination | a role seed review is still needed against the Notion matrix |
| G-201-5 | `BudgetLineDto.BudgetQty`/`BudgetUnitRate` are hidden with the amounts; if the matrix says quantities are visible without amounts, that needs splitting | confirm against the matrix |

## 8. Next

PR #46 carries this branch's base; these commits are pushed to `fix/cst-201-gaps` for review and
should be merged into the CST-201 branch (or reviewed as a follow-up commit set on PR #46).
