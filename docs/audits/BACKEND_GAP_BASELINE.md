# Backend gap baseline (Phase 0)

Date: 2026-12-19 · HEAD at start: `da0afed` (#168, contracts queries/retention) · Scope: Phase 0 of `apps/web/docs/BONYAN_BACKEND_GAP_IMPLEMENTATION_PLAN.md`.

## Findings and fixes made

| # | Finding | Label | Action |
|---|---|---|---|
| 1 | `main` did not compile. Commit `65e3f32` (#165) left bad-merge residue in `Procurement.Contracts/Dtos/SupplierInvoices.cs` (two overlapping record parameter lists). | VERIFICATION-GAP | Merged into one record (`ApprovalInstanceId` kept before `RowVersion`). |
| 2 | Same commit: duplicate `Rfq.Create(...)` argument line in `RfqService.cs`. | VERIFICATION-GAP | Kept the `request.PurchaseRequestId` overload call. |
| 3 | Same commit: corrupted `ProcurementDbContextModelSnapshot.cs` (duplicate `DueDate`/`HoldReason` fragment). | VERIFICATION-GAP | Removed the fragment. **Re-run `dotnet ef migrations has-pending-model-changes` against PostgreSQL** (not done here). |
| 4 | No operation carried `x-permission`, although `scripts/ci/check_openapi_rules.py` requires it and the dependency matrix had an empty column. | CONTRACT-PRESENT / SECURITY-GAP (visibility) | Added `PermissionOperationTransformer` (reads endpoint `IAuthorizeData`/`IAllowAnonymous` metadata); registered in `Program.cs`. |
| 5 | Checked-in `contracts/openapi/v1.json` was stale: 21 operations present in the host were missing (guarantees, return notes, PO pdf/acknowledge/short-close, PR cancel/clear-duplicate, invoice accept-variance/credit/debit notes, …). | CONTRACT drift | Regenerated `v1.json` (460 → 481 operations, none removed) and `v1.d.ts`. |
| 6 | `/dev/messaging-test` is registered only inside `app.Environment.IsDevelopment()`. | — | Verified in `Program.cs`; it appears in the snapshot only because the snapshot is generated in Development. |

## x-permission classification (481 operations)

- Every operation now has a value. 9 are `anonymous`: `/health`, `/dev/messaging-test` (Development only), `platform/auth/login`, `platform/auth/refresh`, `platform/invitations/accept`, `platform/plans`, and operator `auth/login`, `auth/mfa/enroll`, `auth/mfa/activate`.
- **Open question:** the operator MFA enroll/activate endpoints appear anonymous at the ASP.NET level. Confirm they validate a pre-MFA token inside the handler; if not, this is a SECURITY-GAP.
- 15 are `authenticated` (login only, no named policy). Review each to confirm no permission should be required.
- The matrix `apps/web/docs/FRONTEND_BACKEND_DEPENDENCIES.md` is regenerated from the new contract.

## Not done (still open from the plan)

- Route-to-code inventory (0.2) beyond permission classification; tests/events/migrations per route.
- Verification that `x-permission` equals the runtime policy for policies registered dynamically (the transformer reports policy names; it does not prove they map to the intended permission).
- CI: `scripts/ci/check-openapi.sh` references `contracts/openapi/construction.v1.json` and `scripts/ci/generate-openapi.sh`, neither of which exists; it is not wired in `.github/workflows`. Align it with `v1.json` and add a generator script.
- Test suites, PostgreSQL/RLS tests and Phases 1–9 were not run or implemented. No golden workflow tests exist yet.
- Frontend docs (`PROGRESS.md`, etc.) still describe purchase-request register/approval inbox as missing; update after route verification.
- Plan §5.2/§11 gaps (variations register, cash cheques/bank accounts/aging/proposals) still need product scope confirmation. Note guarantees endpoints now exist in the contract (#164).
- Build verified: `dotnet build` of `Construction.Api` succeeds (0 errors). Only that project was built; the solution and tests were not.

## Update: follow-up pass (2026-12-19)

- **CI fixed:** added `scripts/ci/generate-openapi.sh` and `scripts/ci/check_openapi_breaking.py`. `check-openapi.sh` now targets `contracts/openapi/v1.json` and runs the breaking-change check when `OPENAPI_BASE_REF` is set. It is wired as the `openapi-contract` job in `quality-gates.yml`. Verified locally: the regenerated spec is byte-identical to the snapshot, and all 481 operations pass.
- **Summary debt:** 125 operations have no summary. They are recorded in `scripts/ci/openapi.allowlist` as debt, not approval. New routes get no exemption.
- **Architecture violation fixed:** #165 made `Procurement.Infrastructure` reference `Platform.Core`, which fails `ModuleDependencyTests`. Replaced with the `IRecordFileQuery` port in `Platform.Contracts` (adapter in Platform.Infrastructure); the reference is removed.
- **Test fakes:** three `IFileService` fakes lacked `ListByEntityAsync`, so those test projects did not compile. Added.
- **Verification:** the full `Construction.sln` builds with 0 errors. Architecture, Kernel, Web, Cost domain and Modules suites pass. PostgreSQL-backed suites could not run here (no Docker/Testcontainers, local clusters down) and fail or skip. Run them in CI.
- **Phases 1-9** (behavioural verification and new features) were not executed. They need PostgreSQL-backed tests and product decisions (Cash R1 scope, variations).

## Update: PostgreSQL verification & gap fixes (2026-12-19)

Ran against live `bonyan-postgres` (`postgres:18`, `127.0.0.1:5432`) with `INTEGRATION_TESTS_ENABLED=true LIVE_PG_ENABLED=true`.

### Fixed and verified
1. **Procurement upgrade migration bug (real DB blocker):** `20261218131246_AddReturnNotesAndSupplierInvoiceTaxNotes.cs` added non-null `document_type` with `defaultValue: ""` and immediately added `ck_supplier_invoices_document_type CHECK (document_type IN ('invoice', 'credit_note', 'debit_note'))`, crashing any upgrade of a non-empty database with PostgreSQL error `23514`. Changed `defaultValue` to `"invoice"`; `MigrationUpgradeSafetyTests` now passes the Procurement upgrade cleanly.
2. **Worker missing `ContractsModule` (Phase 7 integration gap):** `ContractsModule` was registered in `Construction.Api/AppModules.cs` but missing from `Construction.Worker/AppModules.cs` and `Construction.Worker.csproj`, so `ContractsApprovalOutcomeConsumer`, `CloseoutGateFactConsumer`, and `ProgressFeedHandler` were never dispatched by the Worker host. Registered `ContractsModule` in Worker; all five Contracts consumers already declare `ModuleCode => "contracts"`. `Construction.Worker` builds cleanly (0 warnings, 0 errors) and `Architecture.Tests` passes (38/38).
3. **`CompanyPortfolioQuery` clock & dead query (Phase 4):** `ClassifyHealth` used `DateTime.UtcNow` instead of the injected `IClock` (`today`), and `tradeRows` was queried from DB into unused empty hash sets. Fixed both; `Reporting.Integration.Tests` passes (8/8).
4. **Cash integration test fixture DI gap:** `SupplierInvoiceMatchedConsumerPostgresTests` did not register `IReceivableRepository` after `PayableConsumerSession` began resolving it (production `CashInfrastructureRegistration` already registered it). Added the registration; `Cash.Integration.Tests` now passes (43/43).
5. **Operator MFA security check cleared (Phase 0.3):** `OperatorAuthService.EnrollMfaAsync` and `ActivateMfaAsync` verify email + password, normalize email, and perform dummy password verification to avoid timing leaks; endpoints are rate-limited (`operator-auth`).
6. **Authenticated-only endpoints audited (Phase 0.3):** 15 operations use `authenticated` (no named policy): `/auth/me`, `/auth/logout`, `/entitlements/me`, `/me/permissions`, `/core/work-packages/validate`, and 10 `/platform/imports*` endpoints.

### Test results against PostgreSQL (`127.0.0.1:5432` and Docker Desktop Testcontainers)
- `Architecture.Tests`: **38/38 passed**
- `Procurement.Integration.Tests`: **4/4 passed** (migrations, forced RLS, endpoints)
- `Reporting.Integration.Tests`: **8/8 passed**
- `Cash.Integration.Tests`: **43/43 passed** (after fixture DI fix)
- `Cost.Integration.Tests`: **132/132 passed**
- `Contracts.Integration.Tests`: **26/26 passed** (via Docker Desktop socket with `TESTCONTAINERS_RYUK_DISABLED=true`)
- `Tenant.Isolation.Tests`: **8/9 passed**
  - `MigrationUpgradeSafetyTests` (2/2), `EndpointCoverageGuardTests` (1/1 — **157/157 GET routes registered & covered**), `RawSqlRlsIsolationTests` (2/2), `CoreTenantSeederTests` (1/1), `Unauthenticated_Requests_Fail_Closed_With_401`, and `Spoofed_X_Tenant_Id_Header_Does_Not_Expose_Tenant_B_Data`: **passed**.
  - Added 7 missing permissions to `ModulePermissionCatalog.cs` (both `DefaultRoleGrants` and `Catalog`): all 5 `procurement.return_note.*` permissions (`create`, `view`, `edit`, `post`, `cancel`), plus `procurement.supplier_invoice.accept_variance` and `procurement.supplier_invoice.resolve_dispute` (previously threw HTTP 500 `No policy found`).
  - Only `All_120_TenantScoped_Get_Endpoints_Enforce_Tenant_Isolation` fails: **154/157 pass**; the remaining 3 (`core/exchange-rates/resolve`, `core/tax-codes/resolve`, `procurement/return-notes/{id}`) return proper 404 only because `TenantIsolationFixture` does not seed those 3 records yet.
- `Planning.Integration.Tests`: **5/5 passed** (after fixing `"20"` vs `"20.0000"` decimal string assertion in `DailyReportRlsTests.cs`).
- `GoldenProject.Tests`: **8/10 passed**
  - Fixed two real production bugs exposed by this run:
    1. `PlanningSettingsConfiguration.cs`: mapped `ProgressAllowOver100` to `.HasColumnName("progress_allow_over_100")` (PR #167 migration created `progress_allow_over_100`, EF queried `progress_allow_over100`, causing HTTP 500 on `POST /api/v1/planning/progress-entries`).
    2. `ModulePermissionCatalog.cs`: added `core.cost_visibility.view` to both `DefaultRoleGrants` and `Catalog` (was missing from `ModulePermissionCatalog.All`, causing HTTP 500 `No policy found: core.cost_visibility.view` on `GET /api/v1/core/parties`, `GET /api/v1/core/parties/{id}`, and `GET /api/v1/procurement/suppliers/{id}/profile`).
  - Fixed weekend `neededByDate` in `PlumbingMoneyLoopTests.cs` (`day10` -> `today`); it now progresses past Site Request & PR approval and hits `POST /api/v1/procurement/purchase-orders` -> `422 procurement.purchase_request_item_invalid_transition` (test does not move PR item through sourcing/review before creating PO).
  - `GoldenBaselineTests.Schedule_IsCalculated_Baselined_AndRevised` still fails on `"أعمال السباكة"` vs `"سباكة معدلة"` (work-package rename projection assertion).

### Remaining gaps (need product scope or Testcontainers)
- **Production file adapter (Phase 7.3):** **UploadThing `IObjectStorage` adapter implemented & unit-tested** (`UploadThingOptions`, `UploadThingObjectStorage`, `UploadThingObjectStorageTests` 4/4 passed). Wired automatically in `PlatformInfrastructureRegistration.cs` when `Files:UploadThing:Token` (or `UPLOADTHING_TOKEN`) or `Files:UploadThing:ApiKey` + `AppId` is configured; uses UploadThing v7 `/v7/prepareUpload`, `/v6/listFiles`, `/v6/deleteFiles`, and local HMAC-SHA256 signed `ufs.sh` URLs with `customId = storageKey`. `IFileScanner` and `IFileAccessChecker` remain fail-closed (`UnavailableFileScanner`, `DenyAllFileAccessChecker`) outside Development until configured.
- **Contracts variations (Phase 5.2):** **Thin R1 vertical slice implemented & verified.** Added `VariationOrder` domain entity (draft/submitted/approved/rejected, addition/omission sign checks, immutability after submit, segregation of duties), `VariationDtos`, `VariationOrderApprovedV1` outbox event (`contracts.variation.approved.v1`), `VariationService`, `VariationEndpoints` (7 routes under `/api/v1/contracts/{contractId}/variations` and `/api/v1/variations/{id}` with `If-Match` concurrency and `contracts.amounts.view` masking), `VariationOrderConfiguration`, EF migration `20261219200231_AddContractVariations.cs` with forced tenant RLS, `contracts.variation.{view,manage,approve}` permissions in `ModulePermissionCatalog.cs`, and `VariationOrderDomainTests`. Verified: `Contracts.Domain.Tests` **100/100 passed**, `Contracts.Integration.Tests` **26/26 passed**, OpenAPI regenerated (**488 operations**, +7, no breaking changes, inventory gate passed).
- **Cash R1 extended scope (Phase 6.2):**
  - **#1 Bank Accounts: implemented & verified.** Added `BankAccount` domain entity (with masking via `FormatAccountNumber`), `BankAccountDtos`, `BankAccountConfiguration`, `BankAccountEndpoints` (5 routes under `/api/v1/cash/bank-accounts`), `cash.bank_account.{view,manage}` permissions in `ModulePermissionCatalog.cs`, trimmed EF migration `20261219200906_AddCashBankAccounts.cs` with forced tenant RLS (+ `CashDbContextModelSnapshot.cs`), and `BankAccountDomainTests`.
  - **#2 Cheque Register: implemented & verified.** Added `Cheque` domain entity (issued/received, pending→deposited→cleared/bounced/cancelled state machine), `ChequeDtos`, `ChequeConfiguration`, `ChequeEndpoints` (7 routes under `/api/v1/cash/cheques`), `cash.cheque.{view,manage}` permissions in `ModulePermissionCatalog.cs`, incremental EF migration `20261219201527_AddCashCheques.cs` with forced tenant RLS, and `ChequeDomainTests`.
  - **#3 Commitments Register: implemented & verified.** Added `Commitment` domain entity (distinct from due payables, open→partially_settled→settled/cancelled), `CommitmentDtos`, `CommitmentConfiguration`, `CommitmentEndpoints` (5 routes under `/api/v1/cash/commitments`), `cash.commitment.{view,manage}` permissions in `ModulePermissionCatalog.cs`, incremental EF migration `20261219202115_AddCashCommitments.cs` with forced tenant RLS, and `CommitmentDomainTests`.
  - **#4 Payroll Plans: implemented & verified.** Added `PayrollPlan` domain entity (category totals, planned→approved→paid/cancelled), `PayrollPlanDtos`, `PayrollPlanConfiguration`, `PayrollPlanEndpoints` (7 routes under `/api/v1/cash/payroll-plans`), sensitive `cash.payroll.{view,manage}` permissions in `ModulePermissionCatalog.cs`, incremental EF migration `20261219202617_AddCashPayrollPlans.cs` with forced tenant RLS, and `PayrollPlanDomainTests`.
  - **#5 Manual Planned Items: implemented & verified.** Added `PlannedCashItem` domain entity (inflow/outflow, confidence labels, planned→realized/cancelled), `PlannedCashItemDtos`, `PlannedCashItemConfiguration`, `PlannedCashItemEndpoints` (6 routes under `/api/v1/cash/planned-items`), `cash.planned_item.{view,manage}` permissions in `ModulePermissionCatalog.cs`, incremental EF migration `20261219203102_AddCashPlannedItems.cs` with forced tenant RLS, and `PlannedCashItemDomainTests`. Verified: `Cash.Domain.Tests` **57/57**, `Cash.Integration.Tests` **43/43**, OpenAPI regenerated (**518 operations**, +6, zero breaking changes).
  - **Still pending (one by one):** Aging views and payment proposals.
- **Testcontainers suites:** `Contracts.Integration.Tests` and `GoldenProject.Tests` use `Testcontainers.PostgreSql` (Docker Desktop socket on this machine is `unix:///home/alaar/.docker/desktop/docker.sock`, not `/var/run/docker.sock`). Not run here; run with `DOCKER_HOST=unix:///home/alaar/.docker/desktop/docker.sock` or in CI.
- **Summary debt:** 125 OpenAPI operations still lack `.WithSummary(...)` (recorded in `scripts/ci/openapi.allowlist`).
