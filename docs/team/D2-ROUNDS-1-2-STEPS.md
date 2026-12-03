# D2 Rounds 1–2 — SPEC DIGEST and STEP-BY-STEP (for an agent that has NO Notion copy)
**Companion of:** `docs/team/D2-ROUNDS-1-2-PLAN.md` (read that first: sync step, rounds, workflow rules, quality bar, ticket scope).
**Place this file at:** `docs/team/D2-ROUNDS-1-2-STEPS.md`.

## How to use this file
1. You do **not** have the Notion pages. Requirement sources, in this order: (a) spec files in `docs/specs/` or `PREF/` **if they exist** (search: `git ls-files | grep -iE "pref|specs"`), (b) this digest. If a spec file contradicts this digest, the spec file wins: write the conflict in the report.
2. Certainty tags: **[S]** copied verbatim from the Notion export (Part A3) · **[N]** recorded from reading Notion specs 00 and 08 earlier by the plan author; they cannot be re-checked here, so treat them as requirements **and list every [N] rule you relied on in the report under "Relied on digest"** so the human can confirm it against Notion · **[repo]** observed in the code (always re-verify with `grep`).
3. Never invent a rule that is in neither source: write it as a decision with a default in the report.

---

# PART A — SPEC DIGEST

## A1. Conventions every ticket follows (spec 00) [N]
- **Events:** envelope `eventId` (UUID v7), `type` = `<module>.<aggregate>.<past_verb>.v<N>`, `occurredAt`, `tenantId`, `projectId?`, `actorId?`, `correlationId`, `causationId?`, `payload`. Delivery is at-least-once, in order **per aggregate**; consumers are idempotent (record `(consumer, event_id)`); published only through the outbox **in the same transaction** as the change; every event has a JSON schema in `contracts/events/`; payloads are additive within a version; the consumer translates foreign events in `Integration/Acl` (never uses another module's types in its domain).
- **Errors:** RFC 9457 `application/problem+json` with extension `code` = `<module>.<snake_case>` and bilingual (Arabic/English) texts. Status use: 400 malformed, 401, 403, 404 (also for foreign tenant/project), 409 state conflict or duplicate, 412 stale `If-Match`, 422 business rule, 428 `If-Match` required, 429 rate limit; 5xx never leaks internals.
- **API:** `/api/v1/<module>/<resource>`, plural kebab-case paths, camelCase JSON; `GET` read, `POST` create or **action** (`POST /budgets/{id}/submit`), `PATCH` (merge patch) with `If-Match`; **no free `status` field in PATCH**; keyset pagination (`limit` default 50, max 200, `cursor`); `ETag` on reads; `Idempotency-Key` on creating `POST`s; hidden fields are **omitted**, not nulled.
- **Data:** ids UUID v7; every tenant table has `tenant_id` + forced RLS; money `numeric(18,4)`, quantities `numeric(18,4)` + unit; time `timestamptz` (UTC), business dates in the tenant time zone; no cross-module foreign keys (exceptions: `core.projects`, `core.work_packages`, `core.parties`, `platform.users`); ledger-style tables are append-only.
- **Modules:** one schema and one `DbContext` per module; modules talk through `*.Contracts`; `*.Core` has no EF/ASP.NET; each module declares its permissions and migrations through `IModule`.
- **Cross-cutting rules:** BR-X-02 the four cost states (committed, accrued, invoiced, paid) are kept apart and **never summed**; BR-X-03 an approved/issued record is frozen: a change creates version n+1 with `supersedes_id` and `change_reason`; BR-X-05 a closed period rejects postings; BR-X-07 segregation of duties (nobody approves their own submission); BR-X-10 calculated results store their formula version and inputs.

## A2. Platform pieces already on `main` that you wire to [repo, verify names]
| Need | Where to look (discover the real names) |
|---|---|
| Approvals request/decide, record types, outcome events `platform.approval.approved.v1` / `rejected.v1` | `Platform.Core/Application/Approvals/ApprovalPorts.cs`, `Platform.Infrastructure/Approvals/PostgresApprovalService.cs`, `PostgresApproverDirectory` (real, PLT-107), `docs/team/PLT-204-209-EXECUTION-REPORT.md` |
| Number series | `Platform.Infrastructure/NumberSeries/PostgresNumberSeriesStore.cs` (seeding list incl. `IMP`; **check `BUD`**), the allocator interface used by PLT-206 tests |
| Idempotent POST | `Construction.Web` idempotency middleware and its opt-in endpoint metadata; PLT-205 tests show usage |
| Outbox, idempotent consumer, dead letters | `Construction.Messaging` (`IdempotentConsumer`, `IOutbox`), `Platform.Infrastructure/Jobs/Outbox`, `PlatformApiRegistration` dead-letter endpoints |
| Permissions and roles | `Platform.Contracts/Identity/RbacContracts.cs` (has `IsProjectScoped`), `PlatformModule.cs` (how `IModule.Permissions` and `Migrations` are declared), the authorization policies in `PlatformApiRegistration.cs` |
| Audit log | search `AuditLog` / `audit_log` in `Platform.*` |
| Files | `Platform.Infrastructure/Files`, `Platform.Core/Application/Files` (upload sessions, `IFileService`, object-storage port with the dev provider) |
| Job runner | `Platform.Infrastructure/Jobs/Runner`, `ITenantJobEnablement`, ADR-002 |
| Tenant data | `Platform.Core/Domain/Tenancy/Tenant.cs` (`TimeZone`, `BaseCurrency`) |
| How a module is scaffolded | `git show 53d9508` (COR-101 scaffold from the module template) and `backend/tools/templates/module/README.md` |
| Procurement/Core examples of module code | `backend/src/Modules/Core`, `backend/src/Modules/Procurement` (read only; never edit) |

## A3. Spec 01 excerpts for PLT-210 (verbatim from the Notion export) [S]
### 4.10 Import framework (PLT-E9)

#### `platform.import_types` (global seed, registered in code by modules)

| column | type | null | notes |
|---|---|---|---|
| code | text | no | PK `core.cost_codes`, `contracts.boq_items`, `core.parties`, `core.materials`, `planning.schedule_activities`, `estimating.tender_boq`, `cost.budget_lines` |
| owner\_module | text | no |  |
| name\_ar / name\_en | text | no |  |
| permission\_code | text | no | required to run it (`<module>.<resource>.import`) |
| columns | jsonb | no | column definitions: `key`, `label_ar`, `label_en`, `type`, `required`, `aliases[]`, `example` |
| supports\_skip\_errors | bool | no | per 00 §3.14 |
| max\_rows | int | no | default 20000 |
| template\_file\_id | uuid | yes | downloadable Excel template |

#### `platform.import_batches`

| column | type | null | notes |
|---|---|---|---|
| number | text | no | `IMP-0007` from series `IMP` |
| import\_type | text | no |  |
| project\_id | uuid | yes |  |
| source\_file\_id | uuid | no | the uploaded file |
| source\_label | text | yes | e.g. "BOQ rev 3 from client" (record of source) |
| status | text | no | CHECK in (`uploaded`,`parsing`,`preview_ready`,`committing`,`committed`,`failed`,`cancelled`) |
| mode | text | no | `all_or_nothing` or `skip_errors` |
| mapping | jsonb | yes | detected column mapping, editable before commit |
| options | jsonb | yes | type-specific (e.g. `{ "boqId": "..." }`) |
| rows\_total / rows\_ok / rows\_error / rows\_warning / rows\_committed | int | no | default 0 |
| verification\_status | text | no | CHECK in (`unverified`,`verified`,`rejected`); the importing user (or a second user) marks the batch verified after checking; v3 requires "record of source and verification status" |
| verified\_by / verified\_at | uuid / timestamptz | yes |  |
| started\_at / committed\_at | timestamptz | yes |  |
| error\_report\_file\_id | uuid | yes | downloadable Arabic error list |
| committed\_by | uuid | yes |  |
| Indexes: (tenant\_id, import\_type, created\_at desc), (tenant\_id, status). |  |  |  |

#### `platform.import_rows`

| column | type | null | notes |
| --- | --- | --- | --- |
| batch\_id | uuid | no |  |
| row\_no | int | no | Excel row number |
| raw | jsonb | no | cell values as read |
| parsed | jsonb | yes | typed values after mapping |
| status | text | no | CHECK in (`ok`,`warning`,`error`,`skipped`,`committed`) |
| entity\_id | uuid | yes | created/updated record id after commit |
| Keys: unique(batch\_id, row\_no). Retention: rows purged 90 days after commit (the source file remains). |  |  |  |

#### `platform.import_row_errors`

| column | type | null | notes |
| --- | --- | --- | --- |
| batch\_id / row\_no | uuid / int | no |  |
| column\_key | text | yes |  |
| severity | text | no | `error` or `warning` |
| code | text | no | stable code, e.g. `import.value_required`, `import.duplicate_code`, `import.unknown_unit`; catalogue in section 12 |
| params | jsonb | yes |  |
| message\_ar / message\_en | text | no | rendered at preview time |
| Index: (batch\_id, row\_no). |  |  |  |

### 5.5 Import batch

| From | Action | To | Guard | Who | Side effects |
| --- | --- | --- | --- | --- | --- |
| (none) | upload | `uploaded` -> `parsing` | file type `.xlsx`/`.csv`, row limit | importer with type's permission |  |
| `parsing` | parsed | `preview_ready` |  | system | rows and errors stored |
| `preview_ready` | remap | `parsing` | mapping changed | importer | re-parse |
| `preview_ready` | commit | `committing` -> `committed` | `mode=all_or_nothing` needs 0 errors; `skip_errors` needs type support | importer | one transaction per 1,000 rows in skip mode; `import_commit` audit |
| `parsing`/`committing` | fail | `failed` |  | system | error file |
| `uploaded`/`preview_ready` | cancel | `cancelled` |  | importer |  |

### 6.12 Import

- **BR-PLT-120** Pipeline: upload -> parse -> preview -> commit (3 steps, 00 §3.14). Preview shows the first 200 rows, totals, per-row errors and warnings in Arabic or English per user locale.
- **BR-PLT-121** Column mapping auto-detects by header aliases (Arabic and English, normalised); unmapped required columns block commit.
- **BR-PLT-122** `all_or_nothing`: any error row blocks commit. `skip_errors`: valid rows commit, error rows are exported in the error file; availability per type.
- **BR-PLT-123** Commit is idempotent per batch (`committing` batches are resumable; rows already `committed` are skipped).
- **BR-PLT-124** Every created record carries `source='import'` and `import_batch_id`; `verification_status` starts `unverified` and a different user than the importer must verify when the type flags `requires_second_verification` (BOQ).
- **BR-PLT-125** Numeric parsing accepts Arabic-Indic digits and the Arabic decimal and thousands separators; Excel dates and Hijri strings are rejected with `import.date_unparseable` (Gregorian only on import).
- **BR-PLT-126** Max rows per type (default 20,000), max file 25 MB; 5,000 rows preview under 10 s (00 §3.17).

### 7.8 (import rows only)
### 7.8 Numbers, import, search, jobs, views, localization (PLT-E8, E9, E10, E12, E14, E16)
| GET | `/import-types` | Available imports |  | `code, permission, templateUrl` |  | authenticated, filtered by permission |
| POST | `/imports` | Upload and parse | multipart `typeCode, file, projectId?, mode` | batch | `import_type_unknown, import_too_many_rows, file_type_blocked` | the import type's permission |
| GET | `/imports/{id}` / `/imports/{id}/rows` / `/imports/{id}/errors` | Preview | filters `status` | rows, errors (Arabic messages) |  | importer |
| PUT | `/imports/{id}/mapping` | Re-map columns | `{column: field}` | batch |  | importer |
| POST | `/imports/{id}/commit` / `/cancel` | Commit or cancel | `mode` | batch | `import_has_errors` | importer |
| GET | `/imports/{id}/error-file` | Errors as xlsx |  | file |  | importer |

### 12 (import and file error rows)
| `platform.file_type_blocked` | 422 | Type not allowed | نوع الملف غير مسموح | File type not allowed |
| `platform.file_too_large` | 422 | Over size limit | حجم الملف كبير | File too large |
| `platform.file_not_available` | 409 | Still scanning | الملف قيد الفحص | File is still being scanned |
| `platform.import_type_unknown` | 404 | Bad type | نوع الاستيراد غير معروف | Unknown import type |
| `platform.import_too_many_rows` | 422 | Over row limit | عدد الصفوف يتجاوز الحد | Too many rows |
| `platform.import_has_errors` | 422 | All-or-nothing with errors | يوجد أخطاء تمنع الاستيراد | Errors block import |

### 9 (jobs: import rows)


## A4. Spec 08 digest (Cost control) [N]
### Budget (CST-201, CST-206)
- Tables `cost.budgets` / `cost.budget_lines` as in the plan §5.2. Statuses `draft, submitted, approved, rejected, superseded, cancelled`. Exactly one **current approved** version per project (`is_current`); one **draft** per project (`cost.draft_exists`); versions never deleted; only a draft is editable (`cost.budget_not_editable`); a change after approval creates version n+1 with `supersedes_id` and a mandatory `change_reason` (BR-X-03).
- Budget rules (BR-CST-01…05; BR-CST-03 is the line invariants): categories `material, labour, subcontract, equipment, other` each ≥ 0; `line.total_amount = sum(categories)`; `budget.total_amount = sum(lines.total_amount)`; `budget_qty × budget_unit_rate ≤ line.total_amount`; unique `(budget, work_package, cost_code)`; the cost code must be a **leaf** and **active**; the work package must be active and belong to the project; completeness is checked on submit (`cost.budget_incomplete`); a line violating a rule is `cost.line_invalid`.
- Approval: the spec describes **two steps** (project manager then finance controller); the team decision for this release is **one step routed by amount** through the platform approvals engine (record type `cost.budget`); keep the policy data-driven so a second step can be added without code change. The submitter cannot approve (BR-X-07).
- Integration events (§8.1): `cost.budget.approved.v1` when **version 1** is approved: `budgetId, projectId, version, totalAmount, currency, lines[{workPackageId, costCodeId, totalAmount, categoryAmounts{material,labour,subcontract,equipment,other}, budgetQty?, unitCode?}]`; `cost.budget.revised.v1` for later versions adds `previousVersion`, `kind`, `changeReason`. Published in the same transaction as the approval.
- Error codes: `cost.budget_not_found`, `cost.draft_exists`, `cost.budget_not_editable`, `cost.budget_incomplete`, `cost.line_invalid`, `cost.invalid_state_transition` (409). Codes added by the plan (not from the spec; mark as such): `cost.reference_catalog_unavailable`, `cost.currency_not_supported`.
### Periods (CST-205)
- Periods are calendar months per project; statuses in the spec: `open → accruals_reviewed → forecast_updated → closed → reopened`; **this release implements only `open`, `closed`, `reopened` plus `prepare`** (decision). Late posting policy per tenant: `roll_forward` (default: post in the earliest open period, keep `original_posting_date`, set `is_late_posting`) or `suspend` (park in `cost.posting_suspense`). Reopen needs permission `cost.period.reopen`, a reason (`cost.reason_required`), and the **latest** closed period first (`cost.period_reopen_order`); re-close increments `snapshot_version` and keeps older snapshots. Whoever prepared the period cannot close it (`cost.period_sod`). Posting into a closed period without policy handling is `cost.period_closed`; `cost.period_not_ready` when closing before prepare. Events `cost.period.closed.v1`, `cost.period.reopened.v1`.
### Ledger (CST-202)
- `cost.cost_entries` as in plan §5.6. Posting rules (BR-CST-11…13): **PO issued** ⇒ `commitment` (+committed per line, ex VAT); **goods receipt posted** ⇒ `accrual` (+accrued) and `commitment_consumed` (−committed, same value), sharing one `group_id`; **invoice matched** ⇒ `invoice` (+invoiced) plus `accrual_trueup` so accrued equals the invoice value ex VAT; **payment executed** ⇒ `payment` (+paid). VAT is stored only in `vat_amount_base`. `posting_key = <source_type>:<source_id>:<source_line_id>:<source_version>:<entry_kind>` (reversals append `:<event_id>`). One reversal per entry. Unallocated cost has null work package/cost code and is shown separately. Entries are append-only; `amount_base = round(amount × fx_rate, 4)` computed once. Error `cost.entry_already_reversed`. (Producers are Round 3.)
- **Golden numbers** (plumbing trade): committed gross 900,000; accrued 540,000; invoiced 450,000; paid 300,000; open commitment 360,000; accrued-not-paid 240,000; exposure (open commitment + accrued) 900,000. Invoice true-up: receipt 180,000, invoice 181,200 ex VAT, VAT 14 % = 25,368 ⇒ invoiced +181,200, true-up +1,200, accrued 181,200.

## A5. If a rule you need is in neither source
Choose the safest reversible option, write it as `D-<ticket>-<n>` in the report with the alternative, continue. Never block waiting for Notion.

---

# PART B — DETAILED STEPS (do them in order; do not skip a step)

## B0. Prelude for EVERY ticket (steps P1–P10)
- **P1 Sync:** run STEP 0 of the plan (`fetch`, `pull --ff-only`, confirmations). Stop if anything is off.
- **P2 Branch:** `git fetch origin --prune && git switch -c <branch> origin/main` (names in plan §3). One ticket per branch.
- **P3 Read what you wire to:** open every file listed for the ticket below; write the real class names in your notes (they go into the report).
- **P4 Environment check:** `dotnet --version`; PostgreSQL reachable (`D2_TEST_PG`: look at how an existing live test reads it, e.g. `grep -rn D2_TEST_PG backend/tests | head`, and use the same variable and fixture pattern). No PostgreSQL ⇒ STOP: `BLOCKED (environment)`.
- **P5 Baseline:** `dotnet build backend/Construction.sln -warnaserror` and `dotnet test backend/Construction.sln` on the untouched branch; write the numbers (tests passed/failed/skipped) in your notes. A red baseline is reported, not hidden.
- **P6 Tests first:** write the failing tests of the first slice before the code.
- **P7 Slices:** schema → domain → application → persistence/integration → API → risk tests → docs. After **each** slice: build, run the touched tests, `git add -p`, commit `feat(<TICKET>): <slice>`.
- **P8 Before the PR:** full build and full test run (all suites, live PostgreSQL included); case catalogue (plan 4.4) and security checklist (plan 4.3) walked through; audit-pack files updated (`audit/api/scenarios.yaml`, `audit/db/expectations.yaml`); grep gates on your diff: `git diff origin/main --name-only` then check for `DateTime.UtcNow`, `Thread.Sleep`, `Console.Write`, `TODO` without ticket id, `Skip =`, `.Result`, string-built SQL.
- **P9 Report:** `docs/team/reports/<TICKET>-REPORT.md` (template in plan §6), commit it; update `docs/team/D2-PROGRESS.md`.
- **P10 PR and stop:** `git push -u origin <branch>`; open the PR (title `<TICKET>: <title>`; body = the report; "Depends on #N" if stacked); then STOP.

## B1. PLT-211 — CI/CD gates (branch `feat/plt-211-ci-gates`)
1. P1–P5. Also run locally: `dotnet format backend/Construction.sln --verify-no-changes` and `dotnet list backend/Construction.sln package --vulnerable --include-transitive`; save the output as the **baseline**.
2. Read: `.github/` (CODEOWNERS, `pull_request_template.md`), `docker-compose.yml`, `deploy/docker/initdb/01-roles-schemas.sql`, `backend/global.json`, `backend/Directory.Packages.props`, `docs/team/PLT-204-209-QA-REPORT.md` (known gaps), `audit/README.md`.
3. Create `scripts/quality-gate.sh` implementing the rules in plan 4.2 for **changed files only** (`git diff --name-only origin/main...HEAD`): `DateTime.(UtcNow|Now)` / `DateTimeOffset.(UtcNow|Now)` outside the Kernel clock; `Thread.Sleep`; `Console.Write`; `\.Result\b` and `\.Wait\(\)`; `async void`; `Skip *=` and `[Ignore`; `#pragma warning disable`; `TODO|FIXME|HACK` not followed by `(<TICKET-ID>)`; `catch *\(Exception[^)]*\) *\{ *\}`; interpolated SQL (`\$"` on a line containing `FromSqlRaw|ExecuteSqlRaw|CommandText`); `ManagePackageVersionsCentrally` or `PackageReference ... Version=`; `[AllowAnonymous]`; `new Random(`. Exit 1 with `file:line: rule` lines; honour `scripts/quality-gate.allowlist` (`path|rule|reason`).
4. Create fixtures `scripts/tests/quality-gate/` (one violating file per rule, one clean file, one allow-listed) and `scripts/tests/run-quality-gate-tests.sh` proving: every rule fires, clean passes, allowlist works, unchanged files are not scanned. Run it. Commit.
5. Run the gate over the **whole** repository once to list existing violations; put each one in `scripts/quality-gate.allowlist` with a real reason (they are debt, not approval). Commit.
6. Create `backend/tests/Architecture.Tests/Architecture.Tests.csproj` (xunit, central package versions only, no new package) referencing the module assemblies; implement reflection rules: `*.Core` assemblies do not reference `Microsoft.EntityFrameworkCore*` or `Microsoft.AspNetCore*`; a module references another module only through `*.Contracts`; `Construction.*` shared assemblies reference no `*.Module/Infrastructure/Core` of a module; every `IModule` implementation has a unique non-empty `Code`; every `public const string` in `*ErrorCodes` starts with its module prefix and contains no uppercase; every public endpoint group carries module-code metadata (discover the metadata type). Add to the solution. Run; fix real violations in your lane or allow-list with a reason.
7. Add `scripts/ci/generate-openapi.sh`: start `Construction.Api` (Development, free port), wait for `/openapi/v1.json`, save, stop the process (always, even on failure). Commit the snapshot `contracts/openapi/construction.v1.json`. Add `scripts/ci/check-openapi.sh`: regenerate and diff with the snapshot; fail if different unless env `API_CHANGE_APPROVED=true`; also fail if any operation lacks `summary` or `x-permission` (use `python3`, it exists on runners). If existing operations lack `x-permission`, add it where the endpoint is registered (Platform is in your lane) or allow-list with a reason.
8. Add `scripts/ci/check-events.sh`: every `contracts/events/*.schema.json` is valid JSON, named `<module>.<aggregate>.<verb>.v<N>.schema.json`; the PLT-201 `JsonSchemaValidator` supports every keyword used.
9. Add `scripts/ci/assert-no-skipped.py`: parse the TRX files and fail when a test of the live-database category is skipped or when the executed live-database count is below the number recorded in `docs/runbooks/ci.md`.
10. Write `.github/workflows/ci.yml` with the seven jobs of plan 5.1. For every `uses:` look up the **full commit SHA** of the version you choose (`git ls-remote https://github.com/<owner>/<repo> refs/tags/<tag>` or the GitHub API) and pin it with a trailing comment `# v4.2.2`. The database job: `services: postgres: image: postgres:18`, wait with `pg_isready`, `psql -f deploy/docker/initdb/01-roles-schemas.sql` as the superuser, export `D2_TEST_PG`, run all tests with `--logger trx`, then `assert-no-skipped.py`.
11. Add `.github/dependabot.yml`, update `.github/pull_request_template.md` and `.github/CODEOWNERS` (placeholders for handles, listed in the report as `[decide]`), write `docs/runbooks/ci.md` (job names = required checks, how to reproduce each gate locally, branch-protection steps for the human).
12. Lint: run `actionlint` (download the pinned release binary and verify its checksum) on every workflow; fix all findings.
13. Push the branch and open the PR: the workflow must run and be **green** (evidence for T-211-G01). If it is red because of baseline debt, fix it in separate commits and list them.
14. **Gate-breaking evidence (T-211-G02):** for each gate create a throw-away branch `ci-negative/<gate>` from your branch that breaks only that gate (list in plan 5.1), push, copy the failing run URL into the report, then delete the branch. Do not open PRs for them.
15. Review of the workflow yourself against T-211-S01 (no `pull_request_target`, no `${{ github.event.* }}` inside `run:`, minimal `permissions`, SHAs pinned, no secrets to forks).
16. P8–P10. In the report add the table gate → evidence link → result, and the list of checks the human must mark as required.

## B2. CST-201 — Budget (branch `feat/cst-201-budget`)
1. P1–P5 (PLT-211 merged first if possible: then the CI runs on your PR).
2. Read (P3): `ApprovalPorts.cs` and the approval tests (how `RequestAsync/DecideAsync`, record types and the outcome events work), `PostgresNumberSeriesStore.cs` and the allocator contract (does it take the caller's `DbContext`/transaction? what does it need?), the idempotency opt-in, `RbacContracts.cs`, `PlatformModule.cs`, `git show 53d9508` (module scaffold), `Tenant.cs`, `docs/team/PLT-204-209-EXECUTION-REPORT.md`.
3. **Atomicity check (most important design step).** Submit must be all-or-nothing: budget `submitted` + number `BUD-xxxx` + approval instance. Find out whether the number allocator and the approval service can run on the **same connection/transaction** as `CostDbContext` (how do the existing PLT-206/208 integration tests call them?). If yes: one transaction. If no: do **not** create orphans; use the outbox pattern: in the Cost transaction write the budget as `submitted` with a `pending_approval` marker and publish an internal command event; a Cost consumer creates the approval instance idempotently and stores `approval_instance_id` (and a retry/dead letter protects it). Write the chosen option as `D-201-6` in the report with the test that proves "no orphan approval, no orphan number".
4. **Scaffold the Cost module** by mirroring commit `53d9508` for Cost (projects `Cost.Contracts/Core/Infrastructure/Api/Module`, solution entries, `AppModules.cs` in Api and Worker). Build. Commit alone: `chore(CST-201): scaffold Cost module from template`.
5. `Cost.Contracts`: `Permissions` (view/create/update/submit/cancel/approve/import; mark `approve` sensitive the same way other modules mark sensitive permissions), `CostErrorCodes` (constants + Arabic/English texts in the place the platform codes keep theirs), DTOs.
6. **Domain tests first (U01–U07)**, then the aggregate `CostBudget` (state machine table, invariants, version chain, frozen approved state, `reference_status` gate, domain events `BudgetApproved/BudgetRevised`). No EF, no clock, no IO in `Cost.Core/Domain`.
7. Migration (`CostDbContext`, schema `cost`): tables, the three unique indexes (as raw SQL if that is how Platform does it), forced RLS (`EnableTenantRowLevelSecurity`), the trigger that rejects UPDATE on lines of a non-draft budget, `REVOKE` where append-only. Integration tests I01–I03 (empty DB, RLS as role `app`, unique indexes).
8. Seed series `BUD` (padding 4, scope tenant) in the Platform seeder via an idempotent migration if it is missing; test with a tenant created before and after.
9. Repositories and application handlers: create draft/new version, replace lines (bulk, atomic, recompute totals), remove line, submit, cancel. Use `IClock`; take the number **last**.
10. Register the record type `cost.budget` with approvals (use the mechanism the approvals code and tests use). Build the **outcome consumer** (`IdempotentConsumer`) for `platform.approval.approved.v1`/`rejected.v1`: tenant from the envelope, load the budget by `recordId`, ignore if not `submitted`, else approve/reject: flip `is_current` (old false → new true) and mark the old version `superseded` in one transaction, raise domain events, audit. Subscribe it where the Worker registers consumers.
11. Endpoints (`Cost.Api`), policies per permission, `x-permission`, idempotency on creating `POST`s, `If-Match` on `PATCH`/bulk/delete line, problem+json errors, keyset paging on lists, OpenAPI tags `Cost Budgets`. Confirm names against spec 08 if available, else plan §5.2.
12. Integration tests I04–I16 in the order of the plan table (submit end to end, number rollback, approve/reject/cancel round trips with the **real** approver directory and the **real** outbox dispatcher, duplicate/out-of-order events, failure injection with dead-letter replay, SoD, inbox notification, frozen lines, bulk 5,000 lines). Concurrency C01–C05. Endpoint matrix. Security S01–S06.
13. Audit pack: add the scenarios and DB expectations of plan §5.2.
14. P8–P10. Report: wiring evidence table (piece → real class → test id → result), decisions `D-201-1…6`, gaps `G-201-1` (project scope if absent) and `G-201-2` (field visibility if absent), the "relied on digest" list.

## B3. CST-206 — Budget events (branch `feat/cst-206-budget-events`)
1. P1–P5. CST-201 must be merged (or stack as in plan §3 rule 2).
2. Read the CST-201 domain events and consumer, `Construction.Messaging` (`IOutbox`, envelope), an existing event schema in `contracts/events/` and its contract test, `JsonSchemaValidator` supported keywords.
3. Tests first: mapping tests T-206e-U01 and the outbox/same-transaction tests T-206e-I01/I02.
4. Add `Cost.Core/Integration/Outbound/BudgetEventPublisher` translating domain events to integration events; call it from the CST-201 consumer **inside its transaction** (a minimal change to the consumer: list it in the report).
5. Write the two JSON schemas in `contracts/events/` (keywords supported by our validator only); add the contract tests (valid, missing required, additive optional, wrong type).
6. Tests I03–I07 and F01 (redelivery, ordering, payload size with 5,000 lines against a real subscriber, dispatcher failure and replay).
7. Run `scripts/ci/check-events.sh` if PLT-211 is merged. P8–P10.

## B4. PLT-210 — Excel import framework (branch `feat/plt-210-excel-import`)
1. P1–P5. Round 1 merged (Cost exists).
2. Read the files service and ports (upload session, `IFileService`, storage port/provider), the number allocator (series `IMP`), the job runner registration pattern, `ITenantJobEnablement`, an existing hosted/background registration in the Worker, and Part A3 (verbatim spec) top to bottom.
3. Tests first: U01–U07 (normalisation, numbers, dates, mapping, state machine, error catalogue, chunking).
4. Migration for `import_types`, `import_batches`, `import_rows`, `import_row_errors` exactly as in A3 (forced RLS on the three tenant tables; the global table has no `tenant_id`: grant only what the app needs). Integration I01-style tests for schema/RLS.
5. `Platform.Core/Application/Imports`: `IImportTypeHandler`, `ImportColumn`, `ImportContext`, state machine, mapping detector. No parsing code in Core.
6. `Platform.Infrastructure/Imports`: `XlsxReader` (`ZipArchive` + `XmlReader` with `DtdProcessing.Prohibit`, `XmlResolver = null`), `CsvReader`, header normaliser, number/date parsers, limits (plan 5.4), streaming row enumeration (never load the whole workbook). Security tests S01–S05 and S07 **generate** their hostile files in code.
7. Stores and services: create batch (file via the real file service, number `IMP-` in the same transaction), parse job (`platform_import_parse`), preview, mapping, commit (chunks, resumable, conditional `preview_ready → committing`), cancel, error-file generation (xlsx with `'`-prefixed risky cells), purge job.
8. `ImportTypeSynchronizer` hosted service (idempotent upsert of `import_types` from the registered handlers).
9. Endpoints of A3 §7.8 with policies (per type permission checked in the handler), `x-permission`, rate limits, multipart size cap, idempotency on `POST /imports`.
10. Integration tests I01–I10, concurrency C01–C03, endpoint matrix, security S01–S07 (plan 5.4). Performance I09.
11. Audit pack: scenarios for `/imports` (cross-tenant, idempotency, single winner on commit) and DB expectations for the four tables. P8–P10.

## B5. CST-205 — Period close (branch `feat/cst-205-period-close`)
1. P1–P5. Read the Tenant time-zone handling (how other code converts UTC to tenant time), the CST-201 module code (follow the same layering), spec digest A4 periods.
2. Tests first: U01 (month key incl. DST and leap day), U02–U05.
3. Migration: `cost_periods`, `period_snapshots` (append-only: revoke + trigger), `posting_suspense`, `cost_settings`; forced RLS; indexes; I01.
4. Domain: `CostPeriod` aggregate (prepare/close/reopen, SoD, order rule), `PeriodKey` value object (tenant time zone).
5. Application: get-or-create (`INSERT … ON CONFLICT DO NOTHING` then select), prepare/close/reopen handlers (conditional updates, snapshot rows, outbox events `cost.period.closed.v1`/`reopened.v1` + schemas, audit).
6. `ICostPeriodGuard` in `Cost.Contracts` + implementation (`IsOpenAsync`, `ResolvePostingPeriodAsync` with the tenant policy). The posting lock (`FOR SHARE`) is taken by the ledger writer in CST-202; here prove the lock semantics with **two real connections** (I04).
7. Endpoints, policies (`reopen` sensitive), `If-Match`, idempotency, `x-permission`; E01…E14, S01–S03, concurrency C01–C03.
8. Audit pack (DB expectations for periods/snapshots, scenario `single_winner` on close). P8–P10.

## B6. CST-202 — Cost ledger (branch `feat/cst-202-cost-ledger`; stacked on CST-205 if not merged)
1. P1–P5. Read the CST-205 guard and period code.
2. Tests first: U01–U04 and the trigger/privilege test I02 (it must fail before the migration exists).
3. Migration: `cost_entries` with every constraint, unique and partial unique indexes, CHECKs, `REVOKE UPDATE, DELETE, TRUNCATE ... FROM app`, row and statement triggers, forced RLS. I01–I03.
4. `Cost.Contracts`: `ILedgerWriter`, `LedgerEntry`, `ILedgerReader` read DTOs (no total/spend property). `Cost.Infrastructure`: implementations. The writer requires an open caller transaction, takes `FOR SHARE` on the period, applies the policy, computes `amount_base` in one place, inserts with `ON CONFLICT (tenant_id, posting_key) DO NOTHING`, supports reversals.
5. Integration tests I04–I16 and concurrency/performance C01–C03 (replay storm, posting-vs-close race with two real connections, 200,000-row summary).
6. Read API (`GET /ledger`, `GET /ledger/summary`), permission `cost.ledger.view`, paging caps, no write route; E01…E14, S01–S04.
7. **Finish CST-205:** on close, compute totals per measure with `ILedgerReader` and store them in the snapshot; update the CST-205 tests; test I13.
8. Write `docs/modules/cost.md`: how a producer must call `ILedgerWriter` (transaction, posting-key format, period handling) for Round 3. Audit pack expectations. P8–P10.

## B7. Budget import wiring (branch `feat/cst-201-budget-import`)
1. P1–P5 with PLT-210 and CST-201 merged. 2. Implement `IImportTypeHandler` `cost.budget_lines` in `Cost.Core/Application` (columns, aliases ar/en, permission `cost.budget.import`, `MaxRows 5,000`, skip-errors supported). 3. Commit through the Cost application layer into the draft budget given by `options.budgetId`; lines are `unverified`; totals recomputed in the same transaction; non-draft ⇒ row error `cost.budget_not_editable`. 4. Tests W01–W04, audit scenario for `/imports` with this type. 5. P8–P10.

---

## B8. When something goes wrong
| Problem | Do |
|---|---|
| `git pull --ff-only` refuses | STOP, report; never merge or reset on your own |
| Merge conflict while rebasing a stacked branch | only additive registration files (`Program.cs`, `PlatformApiRegistration.cs`, `PlatformInfrastructureRegistration.cs`, `PlatformModule.cs`, `AppModules.cs`): keep both sides, remove duplicates, check commas; anything else: STOP and report |
| No PostgreSQL / live tests skipped | ticket is `BLOCKED (environment)`; never switch to in-memory |
| A platform service cannot join your transaction | do the atomicity step (B2 step 3); record the decision; do not accept orphans |
| A spec rule is missing | A5: safest default, recorded decision |
| A test is flaky | it exposes a race or a clock dependency: fix the code or use `IClock`; never skip, never retry blindly |
| Build analyzer error in code you did not write | fix only if it is in your lane; otherwise report |
| Need a NuGet package | stop that slice, write `docs/rfc/NNNN-packages.md` (package, version, why), continue with the BCL |
| Review comments after the PR | new commits on the same branch; update the report; do not force-push unless the human asks |

## B9. Command cheat sheet
```bash
git fetch origin --prune && git switch main && git pull --ff-only origin main
git switch -c feat/<ticket-slug> origin/main
dotnet build backend/Construction.sln -warnaserror
dotnet test backend/Construction.sln                         # full run, includes live PostgreSQL tests when D2_TEST_PG is set
dotnet test backend/Construction.sln --filter "FullyQualifiedName~Cost"    # one area
git diff origin/main --stat
git push -u origin <branch>
```
