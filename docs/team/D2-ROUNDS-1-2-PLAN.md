# D2 — Round 1 and Round 2: real-wiring execution plan
**Tickets:** PLT-211, CST-201, CST-206 (Round 1) · PLT-210, CST-205, CST-202 (Round 2)
**Repository:** `bonyancore/bonyan` · **Place this file at:** `docs/team/D2-ROUNDS-1-2-PLAN.md`
**Companion (read together):** `docs/team/D2-ROUNDS-1-2-STEPS.md` = the **spec digest** (the agent has no Notion) + **detailed step-by-step** for every ticket.
**Tags:** `[repo]` observed in the code on `main` · `[spec]` from the Notion exports · `[rec]` recommendation · `[decide]` needs a human (a default is given) · `[verify]` check before relying on it.

---

## 0. ملخص للشخص (بالعربي)
- الملف ده تعليمات للـ agent. الشغل اتقسم **جولتين** من التذاكر اللي **تتربط على طول** بالموديولات الجاهزة في `main` (Platform: الموافقات، الترقيم، الـ outbox، الـ idempotency، الصلاحيات، الملفات، الـ job runner، الـ audit) **من غير أي mock**.
- التذاكر اللي بتعتمد على أحداث مطورين تانيين (CST-203 مشتريات، CST-204 تخطيط، CSH-201 عقود/مشتريات، CSH-202، وفحص الـ cost codes في CST-201) **مش داخلة** هنا، لأنها محتاجة mocks لحد ما الأحداث دي توصل. هتبقى **جولة 3** بعدين.
- **أول حاجة** الـ agent لازم يعملها: يسحب آخر شغل من `main` (انت مش محدّثه). بعدها كل تذكرة في **branch لوحدها** من آخر `main`، وليها **تقرير** ملفه في الـ branch، وبعدها يقف للمراجعة.
- الـ agent **معندوش Notion**: كل المتطلبات موجودة في الملف المرافق `D2-ROUNDS-1-2-STEPS.md` (ملخص المواصفات + مقتطفات حرفية من مواصفة 01 + خطوات تفصيلية لكل تذكرة). ولو حطيت صفحات المواصفات في `docs/specs/` يستخدمها وتكسب على الملخص.
- القسم 7 فيه "التأكيدات": إيه اللي اتأكدت منه من الـ repo وإيه اللي مقدرتش أتأكد منه.

---

## 1. STEP 0 — SYNC FIRST (mandatory, before anything else)

The human has **not** updated this working copy. The repository moved a lot (PLT-205 → PLT-209, identity, roles, Core, procurement). **Do not read tickets, do not write code, do not create a branch until this step is finished and reported.**

```bash
# 1. never work on top of uncommitted or stale state
git status --short                      # must be empty. If not: STOP and tell the human (do not stash silently, do not discard)
git fetch origin --prune --tags
git switch main
git pull --ff-only origin main          # must fast-forward. If it refuses: STOP and tell the human
git log --oneline -15                   # record this list in your report

# 2. confirm the work you build on is really present (all must be true)
git log --oneline | grep -E "PLT-205|PLT-206|PLT-207|PLT-208|PLT-209"     # five tickets merged
ls backend/src/Modules/Platform/Platform.Infrastructure/Identity           # roles/permissions (PLT-107)
ls backend/src/Modules/Platform/Platform.Infrastructure/Approvals          # PostgresApprovalService, PostgresApproverDirectory
ls backend/src/Shared                                                      # Messaging, Persistence, Web, Kernel (+ Testing)
cat backend/global.json && dotnet --version                                # SDK matches
```
Then **read what changed since you last worked** (they decide the real names you wire to):
1. `git diff --stat <your-last-known-commit>..origin/main` (or `git log --stat -20`).
2. `docs/team/D2-PROGRESS.md`, `docs/team/PLT-204-209-EXECUTION-REPORT.md`, `docs/team/PLT-204-209-QA-REPORT.md`, `docs/team/PLATFORM-CLOSURE-REPORT.md`.
3. `docs/adr/*`, `docs/rfc/*`, `backend/src/README.md`, `contracts/README.md`, the module template `backend/tools/templates/module/README.md`.
4. The platform contracts you will call: `Platform.Core/Application/Approvals/ApprovalPorts.cs`, the number-series allocator (search `INumberAllocator|NumberSeries`), the audit log writer (search `AuditLog`), the idempotency opt-in metadata in `Construction.Web`, `PlatformModule.cs` (how a module declares permissions and migrations), `AppModules.cs` in `Construction.Api` and `Construction.Worker`.
5. The specifications. **You have no Notion.** If spec files exist (`git ls-files | grep -iE "pref|specs"`, folders `PREF/` or `docs/specs/`) read them and record the path. Whatever is missing (typically spec 00 and spec 08) you take from **Part A of `docs/team/D2-ROUNDS-1-2-STEPS.md`** (digest + verbatim excerpts) and you list the rules you relied on in the report. Mark a ticket BLOCKED (spec missing) only if **both** the spec and that digest lack a rule you cannot replace with a recorded default decision.

**Step 0 report** (commit it on a docs branch only if the human asks; otherwise paste it in your first message): current `main` SHA, the 15 latest commits, the list of real classes you will wire to (name + path), spec files found, `dotnet --version`, PostgreSQL available (`D2_TEST_PG` set? `psql` works?), anything unexpected. **Stop conditions:** dirty tree, non-fast-forward, missing PLT-205…209 or PLT-107, no PostgreSQL, or the companion file `D2-ROUNDS-1-2-STEPS.md` is absent. In those cases STOP and report; do not improvise.

---

## 2. The split

### 2.1 Why these six, and what "real wiring" means
Everything below connects to code that **already exists on `main`** and is exercised end to end against PostgreSQL. No fake, in-memory substitute or simulator may replace a dependency in these rounds.

| Round | Order | Ticket | Real wiring (verified to exist `[repo]`) |
|---|---|---|---|
| **1** | 1 | **PLT-211** CI/CD gates | the whole solution; `deploy/docker/initdb/01-roles-schemas.sql` (roles `app`, `cc_outbox_dispatcher`); `Directory.Packages.props` (central versions); `audit/` pack; `contracts/` |
| **1** | 2 | **CST-201** Budget | **PLT-208** approvals (`PostgresApprovalService`, `PostgresApproverDirectory` from PLT-107); **PLT-206** numbers (`BUD-0001`); **PLT-107** roles/permissions; **PLT-205** idempotency; **PLT-201/202/204** outbox + idempotent consumer + dead letters; **PLT-204** audit log; **PLT-203** job runner (nothing needed); tenant `BaseCurrency`/`TimeZone`; forced RLS |
| **1** | 3 | **CST-206** `cost.budget.approved.v1` / `revised.v1` | outbox (same transaction), `contracts/events/` JSON schema, contract tests |
| **2** | 1 | **PLT-210** Excel import framework | **PLT-207** files (source file, error file), **PLT-206** (`IMP-0007`), **PLT-203** (parse and purge jobs), **PLT-107** permissions, audit log; and **wires the first real import type `cost.budget_lines`** into CST-201 |
| **2** | 2 | **CST-205** Period close | tenant `TimeZone`; **PLT-107** permissions (`cost.period.close/reopen`); audit log; outbox (`cost.period.closed.v1`); segregation of duties |
| **2** | 3 | **CST-202** Cost ledger | CST-205 guard (`period_id`), forced RLS, append-only grants/trigger, audit log, tenant `BaseCurrency`; finishes the CST-205 snapshot totals |

### 2.2 NOT in these rounds (Round 3, they need other teams' output)
| Ticket / slice | Waiting for | Why it cannot be real today `[repo]` |
|---|---|---|
| **CST-203** cost consumers | Procurement events `purchase_order.issued`, `goods_receipt.posted`, `invoice.matched`, `payment.executed` (PRC-408/409/410) | Procurement has only `PRC-401` (purchase-request state machine) |
| **CST-204** Earned value | Planning events `progress.verified`, `schedule.baselined` (D3) | no Planning code |
| **CSH-201 / CSH-202** Cash | Contracts + Procurement events (D1/D4) | no such events or modules |
| **CST-201 slice "reference validation"** (work package exists/active, cost code is a leaf and active) | Core cost codes and Core events/queries | **no cost-code code anywhere**; `Core.Contracts` has no queries or events `[repo]` |

**CST-201 reference-validation rule (so nothing is mocked and nothing is unsafe):** store `workPackageId` and `costCodeId` as UUIDs, validate **format and tenant ownership only**, and add a column `reference_status` (`unverified` | `verified`). A budget **cannot be submitted for approval** in a non-Development environment while any line is `unverified`, unless the configuration flag `Cost:AllowUnverifiedReferences=true` is set; the default is `false` and the failure is `422 cost.reference_catalog_unavailable` (fail closed). The real check arrives in Round 3 with a Core query port. This is a **feature gate with explicit behaviour**, not a mock.

---

## 3. Workflow rules (non-negotiable)

1. **One ticket = one branch = one PR.** Names: `feat/plt-211-ci-gates`, `feat/cst-201-budget`, `feat/cst-206-budget-events`, `feat/plt-210-excel-import`, `feat/cst-205-period-close`, `feat/cst-202-cost-ledger`.
2. **Base of every branch is the latest `origin/main`**, fetched right before creating the branch. Never branch from another feature branch **unless** the ticket depends on an unmerged PR (CST-206 on CST-201, CST-202 on CST-205). In that case: wait for the merge if the human says so; otherwise create a *stacked* branch, mark the PR "depends on #N", and after #N merges run `git fetch && git rebase --onto origin/main <last-commit-of-the-previous-ticket> <branch>` **before** asking for review. (Stale stacked branches caused the conflicts on PRs #19-#22: do not repeat that.)
3. **Before each new branch: sync again** (`git fetch --prune && git switch main && git pull --ff-only`) and re-run the confirmations of section 1 that matter for the ticket.
4. **Commits:** small, one slice each (schema → domain → application → persistence/integration → API → risk tests → docs), message `feat(CST-201): <slice>`, never commit a red build. **No force-push to `main`; force-push only to your own ticket branch with `--force-with-lease`.**
5. **Never edit** other teams' modules (Core, Procurement, Planning, Contracts…), `Directory.Packages.props` (package changes need an RFC), generated or vendored files, or anything under `PREF/` / `docs/specs/`. Review-flagged files you may touch minimally and must list in the report: `backend/src/Shared/**`, `backend/src/Host/**` (`AppModules.cs`), `backend/Construction.sln`, `contracts/**`, `deploy/**`, `.github/**`, `docker-compose.yml`, `docs/adr/**`.
6. **PostgreSQL is required.** Database behaviour is proven on real PostgreSQL (`D2_TEST_PG` or Testcontainers). If it is not available the ticket is **BLOCKED (environment)**. In-memory fakes never replace these tests.
7. **Statuses (exact words):** `DONE` only if every required test ran and passed on real PostgreSQL and every item of the Definition of Done is ticked; `DONE_WITH_GAPS` with a written list when something could not run (this is not "done"); `BLOCKED`.
8. **After each ticket: write the report, open the PR, then STOP** and wait for the human (or for the PR to be merged) before starting the next ticket. Do not start two tickets in parallel.
9. **Report (the "report idea")** is part of the ticket: file `docs/team/reports/<TICKET>-REPORT.md` committed on the ticket branch **and** pasted into the PR description; then update `docs/team/D2-PROGRESS.md`. Template in section 6. A ticket without its report is not finished.
10. **Never wait for an answer** on an unclear detail: use the default written in the ticket, record it in the report as a decision, continue. If a rule from a spec contradicts this file, follow the **stricter** one and record the conflict.

---

## 4. Quality bar (applies to every ticket)

### 4.1 Definition of Done
- [ ] Section 1 (sync) done and reported; branch created from the latest `origin/main`.
- [ ] Spec rules implemented, each listed in the report as `file + heading/BR id`.
- [ ] `dotnet build backend/Construction.sln -warnaserror` green; no new analyzer warnings.
- [ ] All unit tests, all **live PostgreSQL** tests and the existing suites green; test counts in the report (before/after).
- [ ] Migrations apply on an **empty** database and on a database at `main`'s head; forced RLS on every tenant table; append-only tables have `REVOKE UPDATE, DELETE, TRUNCATE ... FROM app` **and** a blocking trigger (default privileges give `app` full DML on new tables).
- [ ] Every endpoint: permission policy, `x-permission` OpenAPI extension, problem+json errors with `platform.`/`cost.` codes (Arabic + English text), keyset paging where it lists, `If-Match` on mutations, idempotency on creating `POST`s.
- [ ] Events: JSON schema in `contracts/events/`, contract test, published only via the outbox in the same transaction.
- [ ] Audit rows for state changes; no secrets/PII in logs; no TODO/FIXME without a ticket id.
- [ ] Case catalogue (4.4) walked through; every applicable case has a test or a written reason.
- [ ] Security checklist (4.3) walked through and ticked in the report.
- [ ] Report file + PR description written; `D2-PROGRESS.md` updated.

### 4.2 Clean-code rules (reviewers reject violations)
| Rule | Detail |
|---|---|
| Size | method ≤ 40 lines, class ≤ 300 lines, ≤ 5 parameters (use a record), cyclomatic complexity ≤ 10 |
| Layers | endpoints contain no business logic; domain (`*.Core/Domain`) has no EF/ASP.NET/IO; handlers orchestrate; repositories only persist |
| Types | `sealed` by default, records for DTOs, nullable reference types on, enums as strings in JSON, `decimal` for money (`numeric(18,4)`), never `float`/`double` |
| Time/ids | time only from `IClock`; ids UUID v7 from the Kernel helper; business dates in the tenant time zone, stored as UTC |
| Async | no `async void`, no `.Result`/`.Wait()`, `CancellationToken` passed through, no `Task.Run` to fake async |
| Errors | `Result`/`Error` for expected failures, exceptions only for bugs; stable error code constants (no string literals in endpoints); no empty `catch`; never swallow in consumers/jobs |
| Data | parameterised SQL only; no string-built SQL; `AsNoTracking` for reads; no N+1; no `SELECT *` |
| Hygiene | no dead or commented-out code, no `#pragma warning disable`, no magic numbers (named constants/config), no `Console.WriteLine`, no `Thread.Sleep` in tests, no `[Fact(Skip=…)]` |
| Naming | intention-revealing, no abbreviations, one concept per file, public contracts have XML docs |
| Dependencies | a module talks to another only through `*.Contracts`; no new NuGet package without an approved RFC |
PLT-211 turns the grep-able rules above into a CI "quality gate" script; until it exists, run those greps yourself on your diff.

### 4.3 Security baseline (OWASP API Top 10 mapped; tick each in the report)
| # | Risk | Mandatory control and test |
|---|---|---|
| 1 | Broken object-level authorization | every lookup by `(tenant_id, id)` **and** project scope; foreign tenant/project ⇒ **404**; test as tenant B and as a user without the project |
| 2 | Broken authentication | no new anonymous endpoint; dev-header auth stays Development-only; tests for 401 |
| 3 | Broken object-property-level auth | request DTOs have no server-owned fields (`tenantId`, `status`, `isCurrent`, `version`, `number`, `createdBy`); hidden fields omitted, not nulled; mass-assignment test |
| 4 | Unrestricted resource consumption | request-size caps, page-size caps (≤ 200), row caps, rate limits on heavy endpoints, timeouts; uploads/imports bounded |
| 5 | Broken function-level authorization | each action has its own permission (`cost.budget.approve` ≠ `…create`); SoD enforced in the domain, not the UI |
| 6 | Sensitive business flows | approvals/period close/reopen/adjustments need reason + audit + SoD; replay-safe (idempotency/conditional updates) |
| 7 | SSRF | no server-side fetch of user-supplied URLs (none allowed in these tickets) |
| 8 | Security misconfiguration | no secrets in repo/logs; CORS closed; `nosniff`; no stack traces/SQL in errors; least-privilege DB roles; CI uses minimal `GITHUB_TOKEN` permissions |
| 9 | Improper inventory | every endpoint is in OpenAPI with `x-permission`; dev-only endpoints absent from Release builds |
| 10 | Unsafe consumption of APIs/files | imports/uploads treated as hostile (zip bombs, formulas, XXE, type spoofing); events validated against their JSON schema before use |
Always: forced RLS (test as role `app` with raw SQL), transaction-local tenant GUC, parameterised SQL, constant-time comparisons for secrets/hashes, audit append-only, logs carry ids and hashes never raw payloads.

### 4.4 Case catalogue (walk through it for every ticket)
| Group | Cases to cover (test or write why not applicable) |
|---|---|
| Input | null/empty/whitespace, max+1 length, Arabic/RTL text, Arabic-Indic digits, emoji, NUL, SQL/HTML/CRLF injection strings, huge payloads, unknown JSON properties, wrong content type, malformed JSON, duplicates inside one request |
| Numbers/money | 0, negative, 4-decimal boundaries, rounding (round only at the documented step), overflow, currency mismatch, sums equal parts (property tests) |
| Dates/time | tenant time zone vs UTC, Egypt daylight-saving change (last Thursday of October 2026 and the April change), year/month boundaries, leap day, 23:59:59.999 vs 00:00:00 |
| State | every legal transition, **every illegal transition ⇒ 409**, repeat of the same action, action on cancelled/superseded records |
| Concurrency | two identical requests, two conflicting requests, request vs background job, retry after timeout, lost update (`If-Match`), deadlock order |
| Failure | exception before commit, after commit before response, process kill, DB connection drop, handler failure in a consumer (retry/dead letter), partial batch |
| Data volume | empty set, one row, page boundary, 5,000/20,000 rows, long histories, large JSON |
| Security | foreign tenant, foreign project, missing permission, expired/revoked permission on replay, mass assignment, hostile query/path ids, log leakage |
| Compatibility | migration on empty DB and at `main` head, event `v1` payload additive only, OpenAPI diff reviewed, config flags off/on |
| i18n | Arabic and English error texts present for every code, Arabic names round-trip, locale fallback |
| Idempotency/ordering | duplicate delivery, out-of-order version, replay of a processed event, same key different body |

---

## 5. Ticket specifications

> Names of classes you wire to are given as **search hints**: discover the real names with `grep` (they were merged by other people; do not assume). Spec numbers are from the Notion exports: search by heading/rule id.

### 5.1 ROUND 1 — Ticket 1: PLT-211 CI/CD gates (Medium risk, but it protects everything)

**Goal.** `.github/workflows` is empty today `[repo]`; nothing stops a bad merge. Build the gates that make every later PR safe, and document the branch-protection settings the human must switch on.
**Real wiring.** The real solution, real PostgreSQL 18 (same as `docker-compose.yml`), the real init script `deploy/docker/initdb/01-roles-schemas.sql`, the real `audit/` pack, the real `contracts/` folder.

**Deliverables**
| File | Content |
|---|---|
| `.github/workflows/ci.yml` | jobs below; triggers `pull_request` (to `main`) and `push` (to `main`); `permissions: contents: read`; `concurrency` cancel-in-progress for PRs; `timeout-minutes` on every job; `actions/checkout` with `persist-credentials: false`; **all third-party actions pinned to a full commit SHA** (comment with the version); no `pull_request_target`; user-controlled values (branch names, PR titles) only through `env:`, never interpolated into `run:` |
| `.github/dependabot.yml` | weekly, `nuget` (grouped) and `github-actions` |
| `scripts/quality-gate.sh` (+ `scripts/quality-gate.allowlist`) | grep-able rules of section 4.2 applied to **changed files** (new violations fail; pre-existing ones are allow-listed with a written reason) |
| `backend/tests/Architecture.Tests/` | reflection-based rules (no new package; `NetArchTest` is not approved) |
| `contracts/openapi/` snapshot + checker script | OpenAPI generated from the host and diffed against the committed snapshot |
| `docs/runbooks/ci.md` | job names = required status checks, branch-protection steps (below), how to reproduce each gate locally |
| `.github/pull_request_template.md` | add: branch from latest main, report file, tests, security checklist, `Depends on #` |
| `.github/CODEOWNERS` | add the review-flagged paths of section 3 rule 5 (handles supplied by the human `[decide]`) |

**Jobs (names are the required checks)**
1. `build-and-unit`: SDK from `backend/global.json`, restore, `dotnet build backend/Construction.sln -warnaserror`, fast tests (those that need no database). NuGet cache keyed on `Directory.Packages.props`.
2. `database-tests`: `services: postgres:18`; apply `01-roles-schemas.sql` as superuser; export `D2_TEST_PG`; run **all** tests including live PostgreSQL ones; **fail if any database test is skipped** (parse the TRX: skipped tests whose category/trait is the live-DB one must be 0, and the executed count must be ≥ the count recorded in `docs/runbooks/ci.md`, so a silently broken fixture cannot go green).
3. `migrations`: apply every module's migrations on an **empty** database; and, when a previous release tag exists, from that tag's schema to head. Discover how migrations are applied in this repo (README, `Program.cs`, `ModuleDbContext`) and use the same mechanism; `dotnet ef migrations has-pending-model-changes` only if the model snapshot is maintained (QA report says it is stale: **record the decision**, do not fake a pass).
4. `quality`: `dotnet format --verify-no-changes`; `dotnet list package --vulnerable --include-transitive` (fail on High/Critical); `scripts/quality-gate.sh`; central-package bypass check (`ManagePackageVersionsCentrally`, `PackageReference ... Version=`); secret scan (`gitleaks`, pinned) .
5. `openapi-and-contracts`: generate OpenAPI, diff with `contracts/openapi/*.json` (fail on any difference unless the PR has the label `api-change-approved`); every operation has `x-permission` and a summary; every `contracts/events/*.schema.json` is valid JSON, named `<module>.<aggregate>.<verb>.v<N>.schema.json`, uses only the keywords our `JsonSchemaValidator` supports; run the contract tests.
6. `architecture`: the `Architecture.Tests` rules: `*.Core` projects do not reference EF Core/ASP.NET; modules reference other modules only through `*.Contracts`; `Construction.*` shared libraries do not reference modules; every `IModule` has a unique `Code`; every error-code constant starts with its module prefix; every endpoint group carries module-code metadata.
7. `tenant-isolation`: the existing live RLS suites (`Construction.Persistence.Tests`) plus the isolation tests of each module, as role `app`.

**Branch protection (the human does it; you document it)**: require pull request, ≥ 1 approval, code-owner review, the seven checks above, "require branches to be up to date before merging" (this prevents the stale-branch conflicts seen on PRs #19–#22), dismiss stale approvals, no force-push, no deletion.

**Tests of the CI itself (mandatory evidence in the report)**
| ID | Test |
|---|---|
| T-211-G01 | the workflow is green on current `main` (fix any baseline drift in a **separate** commit and list it) |
| T-211-G02 | on throw-away branches, break each gate once and attach the failing run link: format drift, a compiler warning, a failing test, a skipped DB test, a central-package bypass, a vulnerable package version, an operation without `x-permission`, an OpenAPI change, an invalid event schema, a `TODO` without ticket id, a fake secret, a `*.Core` reference to EF Core, a disabled RLS policy in a test migration |
| T-211-U01 | `quality-gate.sh` fixtures: one violating file per rule is flagged, a clean file passes, allow-listed lines pass, only **changed** files are scanned |
| T-211-U02 | `actionlint` (pinned) passes on all workflow files |
| T-211-S01 | review: no workflow uses `pull_request_target`, no `${{ github.event.* }}` inside `run:`, all actions SHA-pinned, `permissions` minimal, no secret reaches fork PRs |
| T-211-P01 | `build-and-unit` p95 < 8 min, `database-tests` < 15 min (cache working) |
**Edge cases:** fork PR (no secrets), path/case differences Windows → Linux, line endings (`.gitattributes`), time-zone data on the runner (`Africa/Cairo`), flaky test policy (no automatic retry: a flaky test is a bug), runner without Docker (nothing may need Docker), concurrent runs on one branch (cancel the older).
**Definition of done:** section 4.1 + T-211-G01/G02 evidence + `docs/runbooks/ci.md` + human told which checks to mark required.

---

### 5.2 ROUND 1 — Ticket 2: CST-201 Budget (HIGH risk)

**Goal.** A versioned, approved cost budget per project, by work package and cost code, with five categories, approved through the **real** platform approvals engine and numbered through the **real** number series.
**Sources.** Spec 08 §4.3, §5.1 (state machine), BR-CST-01…05, §7.1 (API), §8.1 (events), §12 (error codes) `[verify every id in spec 08]`.

**First slice: create the Cost module** (nothing exists but empty folders `[repo]`)
- From `backend/tools/templates/module`: `Cost.Contracts` (Permissions, ErrorCodes, Dtos, Events), `Cost.Core` (Domain, Application, Integration), `Cost.Infrastructure` (`CostDbContext : ModuleDbContext`, schema `cost`), `Cost.Api`, `Cost.Module` (`CostModule : IModule`, `Code = "cost"`, `Permissions`, `Migrations`). Add to `backend/Construction.sln`; register with `services.AddModule<CostModule>(config)` in the `AppModules.cs` of **Api and Worker** (review-flagged: smallest possible change). Confirm the `cost` schema and default privileges exist in `deploy/docker/initdb/01-roles-schemas.sql`.
- `Cost.Domain.Tests` and `Cost.Integration.Tests` already exist as folders under `backend/tests/Modules/Cost/`: create their projects from the Platform test projects (central package versions only).

**Real wiring (each one gets an integration test, section "Tests")**
| Platform piece | Use in CST-201 |
|---|---|
| Approvals (PLT-208 + real `PostgresApproverDirectory`) | on **Submit**: register record type `cost.budget` (discover how a module registers one) and request approval with `amount = total`, `currency = tenant BaseCurrency`, `projectId`; on `platform.approval.approved.v1` / `rejected.v1` for `recordType = cost.budget`: an `IdempotentConsumer` in Cost applies the outcome (first real consumer of approval events) |
| Number series (PLT-206) | on Submit allocate `BUD-0001` **inside the same transaction** with the budget's `CostDbContext` (series `BUD`; if the default seeder lacks it, add it to the Platform seeder with an idempotent migration: padding 4, scope tenant) |
| Permissions (PLT-107) | `CostModule.Permissions`: `cost.budget.view`, `.create`, `.update`, `.submit`, `.cancel`, `.approve` (sensitive), `.import`; policies on every endpoint; role grants through the existing RBAC tables |
| Idempotency (PLT-205) | opt in all creating/acting `POST`s |
| Outbox/consumer (PLT-201/202/204) | consumer retries and dead letters; **no event is published in this ticket** (CST-206 does it): the aggregate raises domain events `BudgetApproved` / `BudgetRevised` |
| Audit log | create, submit, approve/reject (with approver and reason), cancel, supersede |
| Notifications (PLT-209) | the approval notifications already generated by the approvals flow must reach the approver's inbox for `cost.budget` (test it, do not rebuild it) |
| Tenant | `BaseCurrency` (only that currency in this release), forced RLS, transaction-local tenant setting |
| Project scope | search the RBAC contracts for project-scoped assignments/`IProjectScope`; if none exists, enforce tenant + permission only and list it in the report as gap **G-201-1** (never invent a project-access check) |

**Data model** `[spec 08 §4.3; verify]`
```sql
cost.budgets (id, tenant_id, project_id, number text, version int, supersedes_id, change_reason,
  status CHECK IN ('draft','submitted','approved','rejected','superseded','cancelled'),
  is_current bool, total_amount numeric(18,4), currency char(3), approval_instance_id uuid NULL,
  submitted_by, submitted_at, approved_at, row_version/xmin, created_*, UNIQUE (tenant_id, number))
CREATE UNIQUE INDEX ux_budget_current ON cost.budgets (tenant_id, project_id) WHERE is_current;
CREATE UNIQUE INDEX ux_budget_draft   ON cost.budgets (tenant_id, project_id) WHERE status = 'draft';
CREATE UNIQUE INDEX ux_budget_version ON cost.budgets (tenant_id, project_id, version);
cost.budget_lines (id, tenant_id, budget_id, work_package_id, cost_code_id, material, labour, subcontract, equipment, other
  (each numeric(18,4) CHECK >= 0), total_amount, budget_qty, budget_unit_rate, unit_code, reference_status CHECK IN ('unverified','verified'),
  UNIQUE (budget_id, work_package_id, cost_code_id))
```
Forced RLS on both; migrations apply on an empty DB; **no** `updated`/delete of approved versions (an approved budget is frozen: enforce in the domain and with a trigger that rejects UPDATE on lines of a non-draft budget `[rec]`).

**State machine.** `draft → submitted → approved | rejected | cancelled`; an older approved version becomes `superseded` when a new one is approved; `rejected`/`cancelled`/`superseded` are terminal (a new draft copies lines from the chosen version, `version = max + 1`, `change_reason` mandatory for version ≥ 2). Every other transition ⇒ `409 cost.invalid_state_transition`.

**Business rules (BR-CST-03 `[verify]`)**: five categories ≥ 0; `line.total = sum(categories)`; `budget.total = sum(lines)`; `qty × unit_rate ≤ line.total`; unique `(budget, WP, cost code)`; max 5,000 lines; only a draft is editable; one draft and one current budget per project; currency = tenant base currency; reference rule of section 2.2.
**API** (base `/api/v1/cost`, `[verify names in spec 08 §7.1]`): `GET /budgets` · `GET /budgets/{id}` · `GET /projects/{projectId}/budget/current` · `POST /budgets` (draft or new version) · `PATCH /budgets/{id}` (`If-Match`) · `PUT /budgets/{id}/lines:bulk` · `DELETE /budgets/{id}/lines/{lineId}` · `POST /budgets/{id}/submit` · `POST /budgets/{id}/cancel` · `GET /budgets/{id}/compare?with=` (if in spec). Import endpoint arrives with PLT-210 (Round 2).

**Concurrency/race controls.** unique indexes above; submit/approve/cancel are conditional updates (`WHERE status = <expected>`, rows affected must be 1); approval flip (old `is_current=false` → new `true`) in **one transaction** in that order; bulk save replaces lines atomically and recomputes totals in the same transaction; `If-Match` on every mutation; allocate the number last in the transaction; consumer idempotent and tolerant of out-of-order/late events (event for a budget no longer `submitted` ⇒ ignored, logged, never an exception that dead-letters).

**Security.** Section 4.3 plus: `approve` permission is separate; SoD comes from PLT-208 (test it end to end); cost data is sensitive: hide fields per role if the visibility mechanism exists (discover; else gap G-201-2); no cross-tenant read through the consumer (tenant from the envelope sets the context, then RLS); audit rows are append-only.

**Tests (IDs; every row needs a test)**
| Group | Tests |
|---|---|
| **Unit/domain** | U01 each invariant of BR-CST-03 (one test per rule, property test: `sum(lines) == total` for random lines); U02 transition table: all legal, all illegal ⇒ 409; U03 version chain (`max+1`, reason mandatory for ≥ 2); U04 frozen approved budget; U05 money precision/rounding (4 dp, no intermediate rounding); U06 `reference_status` gate (unverified blocks submit unless the flag is on); U07 domain events raised once per approval |
| **Integration (PostgreSQL)** | I01 migration on empty DB and at main head; I02 forced RLS: tenant B sees/updates nothing (raw SQL as `app`); I03 unique indexes: second draft, second current, duplicate line ⇒ constraint ⇒ mapped error; I04 **submit end to end**: number `BUD-0001` allocated, approval instance created with the right amount/currency/project, status `submitted`; I05 number released when the submit transaction rolls back (next budget gets the same number); I06 **approve end to end**: approver (real roles) decides ⇒ outbox event ⇒ Cost consumer ⇒ budget `approved`, `is_current` flipped, previous version `superseded`, audit rows written; I07 reject path (budget `rejected`, reason stored); I08 cancel while `submitted` cancels the approval instance; I09 duplicate delivery of the approval event ⇒ one effect; I10 out-of-order/late outcome for a cancelled budget ⇒ ignored; I11 failure injection: consumer throws before commit ⇒ budget unchanged, retried, then dead-lettered after 5 attempts and **replayable**; I12 SoD: submitter cannot approve (PLT-208 rule, real directory); I13 approver inbox contains the approval notification (PLT-209 real); I14 frozen approved lines: UPDATE on a non-draft budget's lines is rejected by the trigger; I15 base-currency only; I16 5,000-line bulk save < 3 s and atomic (one bad line ⇒ nothing saved) |
| **Concurrency** | C01 two simultaneous approvals of two submitted versions ⇒ exactly one `is_current`; C02 20 parallel creates of a draft ⇒ one succeeds, the rest `cost.draft_exists`; C03 parallel submit and cancel ⇒ exactly one wins; C04 parallel PATCH with the same `If-Match` ⇒ one 2xx, others 412; C05 50 parallel allocations across budgets ⇒ numbers unique and contiguous |
| **Endpoint (EM matrix of the Platform plan)** | E01…E14 for every route: 401, 403 (each permission separately), 404 other tenant/other project, 400/422 per validation code, 409 state, 412/428 `If-Match`, idempotent replay and key reuse (422), mass assignment (`status`, `isCurrent`, `number`, `version`, `tenantId`), pagination caps, hostile input never 5xx, problem+json with `cost.*` code and Arabic+English text, exactly one audit row |
| **Security** | S01 role without `cost.budget.approve` cannot approve even with `update`; S02 revoked permission mid-flow ⇒ 403; S03 tenant B cannot read tenant A's budget by id, by number or through the compare endpoint; S04 hostile strings in `changeReason`/names are stored inertly and rendered escaped; S05 logs contain ids, never amounts per user or payloads; S06 `reference_status` bypass attempts (flag off) ⇒ 422 |
| **Audit pack** | add scenarios `cross_tenant`, `idempotency`, `mass_assignment`, `etag`, `concurrency_create` (numbers), `single_winner` (approve) to `audit/api/scenarios.yaml`; add `cost.budgets/budget_lines` expectations (`ux_budget_current`, `ux_budget_draft`, forced RLS) to `audit/db/expectations.yaml` |
**Decisions (defaults)** D-201-1 one-step approval routed by amount (PLT-208) · D-201-2 `rejected` is terminal, a new draft is the way forward · D-201-3 reference gate as in 2.2 · D-201-4 base currency only · D-201-5 `BUD` series added to the seeder.
**Review checklist:** the approval round trip is proven with the **real** directory and **real** outbox; no fake registered in production DI; number allocation inside the budget transaction; audit rows present; unique indexes exist in the migration (not only in EF config); no endpoint returns another tenant's data; error texts in both languages.

---

### 5.3 ROUND 1 — Ticket 3: CST-206 Budget events (Medium risk)

**Goal.** Let other modules (Procurement's budget check, later Cash) react to approved budgets: integration events `cost.budget.approved.v1` (first approved version) and `cost.budget.revised.v1` (version ≥ 2). Depends on CST-201 (branch from `main` after its merge, or stacked as in section 3 rule 2).
**Real wiring.** The consumer of CST-201 calls an outbound publisher that writes through the real `IOutbox` **in the same transaction** as the approval; JSON schemas in `contracts/events/`; the real `JsonSchemaValidator` and contract tests.
**Payload** `[spec 08 §8.1; verify]`: `budgetId, projectId, version, totalAmount, currency, lines[{workPackageId, costCodeId, totalAmount, categoryAmounts{material,labour,subcontract,equipment,other}, budgetQty?, unitCode?}]`; `revised` adds `previousVersion`, `changeReason`. Envelope fields per PLT-201 (`eventId` v7, `tenantId`, `projectId`, `correlationId`, `causationId` = the approval event id).
**Design rules.** Translate the domain events in `Cost.Core/Integration/Outbound` (only classes there construct integration events); additive changes only within `v1`; schemas use only keywords our validator supports (the PLT-201 follow-up made unsupported keywords fail loudly); `aggregate_id = budgetId`, `aggregate_version = version`; payload size measured: if a 5,000-line budget exceeds the outbox payload limit, **stop and report** (`[decide]` default: publish the full lines up to the limit, never truncate silently).
**Tests**
| ID | Test |
|---|---|
| T-206e-U01 | mapping: domain event → integration event for version 1 (`approved`) and ≥ 2 (`revised`, with `previousVersion` and `changeReason`) |
| T-206e-I01 | approval ⇒ **exactly one** outbox row of the right type, same transaction as the status change; rollback ⇒ none |
| T-206e-I02 | reject, cancel, supersede ⇒ no event |
| T-206e-I03 | redelivery of the approval event ⇒ still one integration event (idempotent consumer) |
| T-206e-I04 | per-aggregate order: version 2 event is never delivered before version 1 to a subscriber |
| T-206e-I05 | the payload validates against its JSON schema; removing a required field from the schema or payload fails the contract test; an additive optional field passes |
| T-206e-I06 | a consumer-side fixture (sample JSON in the test project, written from the spec) deserialises with no loss |
| T-206e-I07 | 5,000-line payload: size recorded, event delivered to a real subscriber registered in the test (no fake publisher) |
| T-206e-S01 | payload contains ids and amounts only: no names, no free text, no secrets; tenant comes from the envelope |
| T-206e-F01 | dispatcher failure ⇒ retry/dead-letter behaviour intact for this event type; replay works |
**Definition of done:** section 4.1 + both schemas in `contracts/events/` + contract tests in CI (`openapi-and-contracts` job).

---

### 5.4 ROUND 2 — Ticket 1: PLT-210 Excel import framework (Medium risk, hostile input)

**Goal.** One import pipeline for all modules: **upload → parse → preview → commit**, with per-row Arabic errors, idempotent commit and a record of source and verification. First real import type wired: `cost.budget_lines` (Cost exists after Round 1).
**Sources.** Spec 01 §4.10 (tables), §5.5 (state machine), §6.12 (BR-PLT-120…126), §7.8 (API), §12 (`platform.import_type_unknown` 404, `import_too_many_rows` 422, `import_has_errors` 422; file errors from §12 files: `file_type_blocked`), spec 00 §3.14 `[verify]`.

**Real wiring**
| Piece | Use |
|---|---|
| PLT-207 files | the uploaded source file and the downloadable error file are stored through the real file service/object-storage port (the merged provider is the dev provider; a missing production provider must fail closed with a clear error, never fall back silently) |
| PLT-206 numbers | batch number `IMP-0007` from series `IMP` allocated in the batch-creation transaction |
| PLT-203 job runner | `platform_import_parse` (tenant-scoped, timeout, no overlap per tenant+batch) and `platform_import_purge` (rows 90 days after commit) |
| PLT-107 permissions | each import type declares `<module>.<resource>.import`; checked on `POST /imports` and on commit |
| Audit log | `import_commit`, `import_cancel`, verification |
| Outbox | event `platform.import.committed.v1` `[verify §8.1]` in the commit transaction |
| Cost (Round 1) | `cost.budget_lines` handler creates lines in a **draft** budget through the Cost application layer (no direct table writes from Platform) |

**Data model** `[spec §4.10]` exactly: `platform.import_types` (global, synchronised from DI-registered handlers at startup by an idempotent hosted service), `platform.import_batches`, `platform.import_rows` (unique `(batch_id,row_no)`), `platform.import_row_errors`; forced RLS on the three tenant tables; indexes as in the spec; `verification_status` unverified/verified/rejected.
**State machine** `[spec §5.5]`: `uploaded → parsing → preview_ready → committing → committed`; `preview_ready → parsing` (remap); `failed`; `cancelled` from `uploaded/preview_ready`. Anything else ⇒ 409.
**Handler contract** (`IImportTypeHandler`, in `Platform.Core/Application/Imports`): `Code`, `OwnerModule`, `PermissionCode`, `Columns` (key, labels ar/en, type, required, aliases, example), `SupportsSkipErrors`, `MaxRows`, `RequiresSecondVerification`, `ValidateAsync(rows, context)` (set-based, no per-row queries), `CommitChunkAsync(rows, transaction)` (runs in the owner module's transaction). Platform never writes another module's tables.
**Parser (no new package: `System.IO.Compression` + `XmlReader`)**: `.xlsx` and `.csv` only; read cached cell values, **never evaluate formulas** (warning `import.formula_ignored`); first sheet; header normalisation (trim, case-fold, remove tashkeel/tatweel, unify alef/yeh/teh-marbuta forms, collapse spaces); alias mapping; numbers accept Arabic-Indic digits and Arabic decimal/thousands separators (BR-PLT-125); Excel serial dates → Gregorian date (handle the 1900 leap-year quirk, serial 60); Hijri strings rejected `import.date_unparseable`; CSV: UTF-8 (BOM aware) and Windows-1256 detection, delimiter detection.
**Pipeline rules.** Preview shows the first 200 rows + totals + errors (locale); `all_or_nothing` blocks on any error (`import_has_errors`); `skip_errors` only if the type supports it, in chunks of 1,000 and with an error file; commit is **idempotent and resumable** (rows already `committed` skipped); every created record carries `source='import'` and `import_batch_id`; a second user must verify when the type requires it; 25 MB file cap, 20,000 rows default, 5,000-row preview < 10 s.
**API** (base `/api/v1/platform`, from §7.8): `GET /import-types` · `POST /imports` (multipart `typeCode, file, projectId?, mode`; returns the batch, `202` while parsing) · `GET /imports/{id}` · `GET /imports/{id}/rows` · `GET /imports/{id}/errors` · `PUT /imports/{id}/mapping` · `POST /imports/{id}/commit` · `POST /imports/{id}/cancel` · `GET /imports/{id}/error-file`.

**Security (files are hostile)**
| Threat | Control | Test |
|---|---|---|
| Zip bomb / decompression DoS | cap compressed size, total uncompressed size (e.g. 200 MB), entry count (≤ 1,000), per-entry ratio; count real rows (ignore the `<dimension>` attribute); abort early | S01 |
| XXE / entity expansion | `DtdProcessing.Prohibit`, `XmlResolver = null`, `MaxCharactersFromEntities`/document caps | S02 |
| Type spoofing | check magic bytes (`PK\x03\x04`), reject `.xlsm`, `.xlsb`, OLE-encrypted, files with `vbaProject.bin`, external relationships | S03 |
| Formula/CSV injection | formulas never evaluated; in the **error xlsx** every cell starting with `= + - @ \t \r` is prefixed with `'` | S04 |
| Resource exhaustion | row/column caps (columns ≤ 200), parse timeout, memory cap, max 2 active batches per tenant, rate limit on upload | S05 |
| Cross-tenant/ownership | batches by `(tenant, id)`; only the importer (or a holder of the type's permission) previews/commits; foreign ⇒ 404 | S06 |
| Double commit | conditional transition `preview_ready → committing`; second call ⇒ 409 | C01 |
| Path/filename tricks | file name sanitised for display, never used as a path; nothing is extracted to disk | S07 |

**Tests**
| Group | Tests |
|---|---|
| Unit | U01 header normalisation (Arabic variants); U02 numeric parsing matrix (Arabic-Indic digits, `٫` `٬`, negatives, scientific, blanks); U03 Excel serial dates incl. serial 60 and 1904 workbooks, Hijri strings rejected; U04 mapping auto-detect and required-column block; U05 state machine legal/illegal; U06 error catalogue: every `import.*` code has ar+en text; U07 chunking boundaries (999/1,000/1,001 rows) |
| Integration (PostgreSQL, real files generated in the test) | I01 happy path upload→preview→commit creates records with `source='import'`; I02 `all_or_nothing` with one bad row ⇒ nothing committed; I03 `skip_errors` ⇒ valid rows committed, error file downloadable and correct; I04 commit **resumed after a crash** mid-chunk (kill the transaction) ⇒ no duplicates, rest committed; I05 remap re-parses; I06 `IMP-0007` numbering and rollback release; I07 parse runs on the real job runner with timeout; purge job removes rows after 90 days only; I08 RLS/tenant isolation (raw SQL as `app`); I09 20,000 rows commit < 60 s, 5,000-row preview < 10 s; I10 file service and number series failures roll the batch back cleanly |
| Real wiring (Cost) | W01 `cost.budget_lines` import into a draft budget adds lines and recomputes totals; W02 into a non-draft budget ⇒ error row `cost.budget_not_editable`; W03 permission `cost.budget.import` required; W04 unverified references flagged on imported lines |
| Concurrency | C01 20 parallel commits of one batch ⇒ one wins; C02 two importers on different batches progress independently; C03 cancel vs commit race ⇒ one wins |
| Security | S01…S07 above (generate the bomb/XXE/xlsm samples in code, never commit binary samples) |
| Endpoint | E01…E14 EM matrix incl. multipart: missing file, wrong content type, 26 MB, 20,001 rows ⇒ `import_too_many_rows`, unknown type ⇒ 404, hostile query strings |
**Edge cases to cover:** empty sheet, header only, duplicate header names, extra blank columns/rows, merged cells, trailing spaces, numbers stored as text, 1,000-char cells, Arabic digits in codes, rows with only formulas, CSV with embedded newlines/quotes, BOM, mixed encodings, same file uploaded twice (new batch, same checksum recorded), tenant with no `IMP` series.
**Decisions (defaults):** D-210-1 parse always in a job (`202`) · D-210-2 only `.xlsx`/`.csv` · D-210-3 first real type is `cost.budget_lines` with UUID columns `workPackageId`/`costCodeId` (lines created `unverified`; code-based import arrives with the Core catalogue in Round 3).
**Definition of done:** section 4.1 + the security samples generated and rejected + audit scenarios for the endpoints + `audit/db/expectations.yaml` rows for the four tables.

---

### 5.5 ROUND 2 — Ticket 2: CST-205 Period close (HIGH risk)

**Goal.** Cost periods (calendar months per project in the tenant's time zone) that can be prepared, closed and reopened with a reason; a synchronous guard other code calls before posting; snapshot of each close. Spec 08 §5.4, BR-CST-19…26, BR-X-05 `[verify]`.
**Real wiring.** Tenant `TimeZone` (real value on the tenant), PLT-107 permissions, audit log, outbox events `cost.period.closed.v1` / `cost.period.reopened.v1` (+ JSON schemas), SoD, forced RLS. The ledger writer (CST-202, next) calls the guard; until then the guard is exercised with **real PostgreSQL transactions** that hold the period lock.

**Data model.** `cost.cost_periods (id, tenant_id, project_id, year, month, status CHECK IN ('open','closed','reopened'), prepared_by, prepared_at, closed_by, closed_at, reopened_by, reopened_at, reopen_reason, snapshot_version int default 0, UNIQUE (tenant_id, project_id, year, month))`, `cost.period_snapshots (id, tenant_id, period_id, snapshot_version, closed_at, closed_by, totals jsonb NULL)` (append-only; totals filled by CST-202), `cost.posting_suspense` (used by the `suspend` policy, populated by CST-202), `cost.cost_settings (tenant_id PK, late_posting_policy CHECK IN ('roll_forward','suspend') DEFAULT 'roll_forward')`. Forced RLS; snapshots append-only (revoke + trigger).
**Rules (defaults where the spec is silent).**
- Period key = month of the **date in the tenant time zone** (`Africa/Cairo`, with the Egypt daylight-saving change).
- Actions: `prepare` (records `prepared_by`), `close` (requires prepared; **closer ≠ preparer** ⇒ `409 cost.period_sod`), `reopen` (permission `cost.period.reopen`, reason mandatory and not blank ⇒ `cost.reason_required`, only the **latest** closed period unless later ones are reopened first ⇒ `cost.period_reopen_order`); re-close increments `snapshot_version` and keeps older snapshots.
- `ICostPeriodGuard` in `Cost.Contracts`: `IsOpenAsync(projectId, date)` and `ResolvePostingPeriodAsync(...)` (policy `roll_forward`: earliest open period with `original_posting_date` kept and a late-posting flag; `suspend`: signals suspense). Created lazily per month by `GetOrCreate`.
- Accrual-review / forecast sign-off states of the spec are **out** of this ticket `[decide]` default; do not build them.
**API** (base `/api/v1/cost`, `[verify]`): `GET /periods?projectId&year` · `GET /periods/{id}` · `POST /periods/{id}/prepare` · `POST /periods/{id}/close` · `POST /periods/{id}/reopen` (body `reason`) with `If-Match`, idempotency, permissions `cost.period.view/prepare/close/reopen` (`reopen` sensitive).
**Races.** Posting does `SELECT ... FROM cost.cost_periods ... FOR SHARE` before inserting; close/reopen do a conditional `UPDATE ... WHERE status = <expected>` (exclusive lock) so they wait for in-flight postings and later postings see the new status; double close ⇒ one wins (409); get-or-create is `INSERT ... ON CONFLICT DO NOTHING` + select.
**Security.** reopen and close are high-privilege: separate permissions, reason, audit, event, rate limit; SoD in the domain; foreign tenant/project ⇒ 404; replayed events or requests cannot bypass the guard (the guard lives in the writer, not the API).
**Tests**
| Group | Tests |
|---|---|
| Unit | U01 month key in tenant time zone: `2026-10-31T21:59:59Z` is October, `…22:00:00Z` is November (Cairo UTC+2 after the DST end); April DST start boundary; leap day 2028-02-29; year end; U02 state machine legal/illegal; U03 SoD; U04 reopen order rule; U05 reason validation (null, empty, spaces, 1 char, valid) |
| Integration (PostgreSQL) | I01 migration + forced RLS + append-only snapshots (revoke + trigger, raw SQL as `app`); I02 get-or-create under 50 parallel calls ⇒ one row; I03 prepare→close→reopen→re-close ⇒ `snapshot_version` 1,2 and both snapshots kept; I04 **lock behaviour**: a transaction holding `FOR SHARE` delays `close` until it commits, and a posting started after the close sees `closed` (two real connections); I05 reopen out of order ⇒ error; I06 events `closed/reopened` in the outbox, same transaction, none on failure; I07 audit rows with actor and reason; I08 settings default `roll_forward` per tenant, tenant isolation |
| Concurrency | C01 20 parallel `close` ⇒ one 2xx, rest 409; C02 close vs reopen race; C03 close vs 100 parallel `IsOpen` reads ⇒ no errors |
| Endpoint | E01…E14 matrix; `reopen` without `If-Match` ⇒ 428; hostile `reason` stored inertly |
| Security | S01 user without `cost.period.reopen` ⇒ 403 even with `close`; S02 preparer closing ⇒ 409 `cost.period_sod`; S03 tenant B cannot read/modify tenant A's periods |
**Definition of done:** section 4.1; the guard published in `Cost.Contracts`; the closing path ready for CST-202 (which adds totals and the posting-policy integration tests).

---

### 5.6 ROUND 2 — Ticket 3: CST-202 Cost ledger (HIGH risk)

**Goal.** The append-only ledger that keeps the four cost states apart (**committed, accrued, invoiced, paid**; VAT separate; no combined total anywhere) and is the single write path for all later cost postings. Spec 08 §4.3, BR-CST-11…18, spec 00 BR-X-02 `[verify]`.
**Real wiring.** CST-205 periods and guard (every entry has a `period_id`; posting takes `FOR SHARE` on the period), forced RLS, append-only DB protection, tenant `BaseCurrency`, audit/outbox where the spec says, and **the final slice of CST-205**: closing a period computes and stores real totals from this ledger in the snapshot. **By design there are no producers in this round:** the consumers that post from procurement events are CST-203 (Round 3); the writer is therefore proven by direct integration tests and by the close snapshot, and exposed read-only through the API.

**Data model** (recipe in the team files is the starting point; the spec wins): `cost.cost_entries (id, tenant_id, project_id, work_package_id NULL, cost_code_id NULL, measure CHECK IN ('committed','accrued','invoiced','paid'), entry_kind, amount numeric(18,4) signed, currency, fx_rate numeric(18,8), amount_base numeric(18,4), vat_amount_base numeric(18,4) default 0, posting_date, original_posting_date NULL, is_late_posting, period_id, source_type, source_id, source_line_id NULL, source_version, posting_key text, reverses_entry_id NULL, group_id NULL, reason NULL, created_at)` with
- `UNIQUE (tenant_id, posting_key)`, partial `UNIQUE (reverses_entry_id) WHERE reverses_entry_id IS NOT NULL`, indexes `(tenant_id, project_id, work_package_id, cost_code_id, measure)` and `(tenant_id, project_id, period_id, measure)`;
- `CHECK (sign(amount) = sign(amount_base) OR amount = 0)`;
- **no `UPDATE`/`DELETE`/`TRUNCATE`**: `REVOKE ... FROM app` **and** `BEFORE UPDATE OR DELETE` row trigger and `BEFORE TRUNCATE` statement trigger raising;
- forced RLS; **no column or DTO property named total cost/spend/total**.
**Writer** `ILedgerWriter` (in `Cost.Contracts`, implemented in Infrastructure; must run inside the caller's transaction, otherwise `InvalidOperationException`): `PostAsync(entries)`: resolve the period via the guard; lock `FOR SHARE`; closed ⇒ apply the tenant policy (`roll_forward` or `suspend` into `cost.posting_suspense`); compute `amount_base = round(amount × fx_rate, 4)` in **one place**; insert with `ON CONFLICT (tenant_id, posting_key) DO NOTHING` and return how many were new; `ReverseAsync(entryId, reason, postingKey)` writes the opposite-sign row (unique ⇒ `cost.entry_already_reversed`). `ILedgerReader`: totals **per measure** by project/WP/cost code/period (never summed across measures).
**API** (read-only, `[verify]`): `GET /ledger` (filters `projectId, workPackageId, costCodeId, measure, periodId, from, to`, keyset paging ≤ 200) · `GET /ledger/summary?projectId=` (rows per measure and category) · permission `cost.ledger.view`. **Close snapshot:** `POST /periods/{id}/close` now stores real `totals` per measure.
**Security.** Cost data is sensitive: field visibility if the mechanism exists (else gap G-202-1); only `ILedgerWriter` may insert (architecture test: no other class touches `cost_entries`); raw SQL as `app` cannot UPDATE/DELETE/TRUNCATE; DTOs expose no editable field; logs never contain amounts per user.
**Tests**
| Group | Tests |
|---|---|
| Unit | U01 `amount_base` rounding (4 dp, banker's vs away-from-zero as the spec states), property test `|amount_base − amount×fx| ≤ 0.00005`; U02 posting-key format; U03 sign rules; U04 policy decision table (open / closed + roll_forward / closed + suspend / reopened) |
| Integration (PostgreSQL) | I01 migration + forced RLS + indexes; **I02 UPDATE, DELETE and TRUNCATE all fail as role `app` through raw SQL, and fail even with a granted privilege because of the triggers (test with the owner role and the grant temporarily given)**; I03 duplicate `posting_key` ⇒ one row, second returns 0 new; I04 second reversal ⇒ `cost.entry_already_reversed`; reversal restores totals exactly; I05 **replay storm**: 10,000 posting requests applied twice in random order ⇒ identical ledger and totals; I06 unallocated entry (null WP/cost code) posted and shown separately; I07 closed period + `roll_forward` ⇒ posted in the earliest open period with `original_posting_date` and late flag; I08 closed period + `suspend` ⇒ row in suspense, none in the ledger; I09 reopen then post ⇒ normal; I10 **posting vs close race** with two real connections ⇒ no entry in a closed period; I11 VAT only in `vat_amount_base`, never in a measure; I12 summary never mixes measures (golden numbers: committed 900,000, accrued 540,000, invoiced 450,000, paid 300,000, open commitment 360,000); I13 close snapshot totals equal the summary at close time and stay unchanged by later reopen/re-close (version 2 has new totals, version 1 untouched); I14 writer outside a transaction ⇒ exception, nothing written; I15 tenant isolation incl. raw SQL; I16 FX: same-currency rate 1, foreign currency without rate ⇒ validation error |
| Concurrency/perf | C01 1,000 parallel postings with 30 % duplicate keys ⇒ exact distinct count, no deadlock; C02 200,000 entries: summary query p95 < 2 s with the indexes; C03 failure injection: connection killed after insert before commit ⇒ nothing persisted |
| Endpoint | E01…E14: paging caps, filters, hostile input, 403/404, no write route exists (`POST/PUT/PATCH/DELETE /ledger` ⇒ 404/405) |
| Security | S01 reflection test: no DTO/entity property named like total/spend; S02 only `ILedgerWriter` references the table (architecture rule); S03 tenant B sees nothing; S04 permission `cost.ledger.view` required |
| Audit pack | `audit/db/expectations.yaml`: `cost.cost_entries` in `append_only`, unique `(tenant_id, posting_key)` and `(reverses_entry_id)`; no float money columns |
**Definition of done:** section 4.1 + I02/I05/I10 green on PostgreSQL + the closing snapshot slice merged + an "adding a producer" note in `docs/modules/cost.md` for Round 3 (what CST-203 must call and the posting-key format).

---

### 5.7 ROUND 2 — Wiring slice: budget import (after PLT-210 and CST-201 are merged)
Branch `feat/cst-201-budget-import` from the latest `origin/main`: register the import type `cost.budget_lines` (columns, aliases ar/en, permission `cost.budget.import`, `MaxRows` 5,000, `SupportsSkipErrors` true), commit through the Cost application layer into a **draft** budget (`options.budgetId`), lines `unverified`, totals recomputed in the same transaction; tests W01…W04 of section 5.4, plus the audit scenario for `POST /imports` with this type. Small PR, own report.

---

---

## 6. Report template (one file per ticket: `docs/team/reports/<TICKET>-REPORT.md`, also pasted in the PR)
```markdown
# <TICKET> — <title>   ·   Status: DONE | DONE_WITH_GAPS | BLOCKED
Branch: <name> · PR: #<n> · Base: origin/main @ <sha> (fetched <date/time>) · Depends on: <#n or none>

## 1. Sync evidence (STEP 0)
`git log --oneline -15` (paste) · confirmations of plan §1 (PLT-205…209 present, PLT-107 present, specs found at <path> or digest used) · `dotnet --version` · PostgreSQL: <how/where, version>

## 2. What was built (5–10 lines, plain language)

## 3. Spec rules covered
| Rule / section | Source (spec file+heading, or "digest A4") | Implemented in (file) | Test id |
Relied on digest [N]: <every rule taken from the digest, so the human can confirm it in Notion>

## 4. Real wiring evidence
| Platform piece | Real class used (name + path) | Test id | Result |
(no fake registered in production DI: state how you checked)

## 5. Files changed
Own module/tests: <list> · **Review-flagged** (Shared, Host, .sln, contracts, deploy, .github, docs/adr): <list + why each>

## 6. Tests
Before → after (unit / live PostgreSQL / total) · skipped: must be 0 · CI run link · commands to reproduce · audit pack scenarios added

## 7. Case catalogue (plan §4.4): group → covered by test ids, or "n/a because …"
## 8. Security checklist (plan §4.3): items 1–10 ticked with the test id for each
## 9. Clean-code gates: build -warnaserror · format · quality-gate output · analyzer warnings (0)
## 10. Decisions taken (D-…): decision · default or new · alternative · who must confirm
## 11. Gaps and risks (G-…): what is not covered, why, impact, proposed owner/ticket
## 12. How to review (5 commands/steps) and what to look at first
## 13. Next action: <what happens when this PR is merged>
```
A ticket without this file is not finished.

**Round report** (after the last ticket of a round, `docs/team/reports/ROUND-<n>-REPORT.md`): table ticket → PR → status → test counts → gaps; what the next round needs from other people; confirmation that no mock or fake was introduced.

---

## 7. Assurances (التأكيدات) — what the plan author verified and what not

**Verified in the repository (`main` @ `d36b7b6`, 2026-12-01):**
1. PLT-205, 206, 207, 208, 209 are merged; PLT-107 (roles/permissions) is merged and a **real** `PostgresApproverDirectory` is registered, so approvals can be wired for real.
2. Cost and Cash have only empty folders (no `.csproj`); the module template exists; `AppModules.cs` registers only the Platform module (Core is scaffolded but not registered there).
3. There are **no cost codes anywhere** and `Core.Contracts` has no queries or events; no module publishes events (`contracts/events/` is empty). Planning, Contracts and Cash have zero C# files. Procurement has the purchase-request workflow only (PRC-401…403): no order/receipt/invoice/payment events. This is exactly why CST-203, CST-204, CSH-201/202 and the cost-code check are **not** in these rounds.
4. Series `BUD` is **not** in the seeder (only `IMP` etc.) ⇒ CST-201 must add it.
5. `initdb` already creates the module schemas (`cost`, `cash` included); the role `app` gets full DML on new tables by default ⇒ append-only tables need an explicit `REVOKE` plus trigger.
6. `Tenant` carries `TimeZone` and `BaseCurrency`; `RbacContracts` has `IsProjectScoped` (project-scoped assignments exist; whether a project-scope check service exists must be discovered: gap G-201-1 if not).
7. The D2 working pack (AGENTS.md, `scripts/d2`, Runbook/Brief/Playbook/Recipes) is **not on `main`** (only `D2-PROGRESS.md` and the reports are). These two files are therefore written to be **self-sufficient**. Decide whether to commit the pack too.

**Not verifiable by the plan author (so marked `[verify]` or `[N]`):**
- Notion specs **00** and **08** were not readable in this session: everything tagged [N] comes from an earlier reading; the agent lists what it relied on, you confirm in Notion.
- Real names of the number allocator, audit writer, idempotency opt-in metadata, approval record-type registration, project-scope service: the agent discovers them (steps B2.2).
- Nothing was built here (no .NET 10, no PostgreSQL results for PLT-205…209: the QA report says they were not run); **the first thing the PLT-211 CI proves is whether the merged work really passes on PostgreSQL**. If it does not, fix that before CST-201.
- GitHub settings (branch protection, required checks) cannot be changed by files: the human does it (steps in `docs/runbooks/ci.md`).

**Decisions that need a human (defaults are written so the agent never waits):** handles for CODEOWNERS · which CI jobs to mark required · whether to commit the D2 pack · project-scope gap · approval of the `Cost:AllowUnverifiedReferences` fail-closed design · the first import type using UUID columns until the Core catalogue exists.

**Why this order:** CI first (it guards the rest) · CST-206 after CST-201 (needs its events) · CST-205 before CST-202 (entries need `period_id`) · PLT-210 before the budget-import slice · the four mock-dependent tickets wait for other teams.

---

## 8. Kickoff prompts

### 8.1 Round 1
```
You are D2 (Zeyad) on Construction Connect. Read, in order: docs/team/D2-ROUNDS-1-2-PLAN.md, then
docs/team/D2-ROUNDS-1-2-STEPS.md (you have NO Notion: Part A of that file is your specification), then docs/team/D2-PROGRESS.md if it exists.

STEP 0 FIRST, before reading tickets or writing code: sync with the latest work (the human has not updated this working copy).
Follow plan section 1 exactly: clean tree, git fetch, git pull --ff-only on main, record `git log --oneline -15`, confirm PLT-205..209 and PLT-107 are present,
read what changed, find the specs (PREF/ or docs/specs/) or use the digest, check PostgreSQL (D2_TEST_PG). Report the Step 0 result in your first message.
If anything in the stop conditions applies, STOP and tell me.

ROUND 1, in this order: PLT-211, then CST-201, then CST-206.
- Real wiring only: connect to the platform code that exists on main (approvals, number series, outbox, idempotency, permissions, audit). No mocks, fakes or in-memory substitutes.
- One ticket = one branch from the latest origin/main = one PR. Follow Part B of the steps file, step by step.
- Database behaviour is proven on real PostgreSQL. Without it the ticket is BLOCKED (environment).
- Each ticket ends with its report file docs/team/reports/<TICKET>-REPORT.md (template in plan section 6) committed on the branch and pasted in the PR. Then STOP and wait for me. Do not start the next ticket until I say so or the PR is merged.
- Never edit other teams' modules, Directory.Packages.props, or specs. No package without an RFC. Review-flagged files only minimally and listed in the report.
- Status words: DONE, DONE_WITH_GAPS, BLOCKED. Never DONE with a skipped, failing or missing required test.
- Never wait for an answer on an unclear detail: use the default in the ticket, record it as a decision, continue.
Start with Step 0 now.
```
### 8.2 Round 2 (only after the Round 1 PRs are merged)
```
You are D2 (Zeyad). Read docs/team/D2-ROUNDS-1-2-PLAN.md and docs/team/D2-ROUNDS-1-2-STEPS.md (you have no Notion), then docs/team/D2-PROGRESS.md.
Repeat STEP 0 (sync) first: the repository changed since Round 1. Confirm that PLT-211, CST-201 and CST-206 are merged; if not, STOP and tell me.
ROUND 2, in this order: PLT-210, CST-205, CST-202, then the small wiring slice "budget import" (steps B7).
Same rules as Round 1: real wiring only, one branch and PR per ticket from the latest origin/main (CST-202 may be stacked on CST-205 only if CST-205 is not merged yet, with the rebase procedure of plan section 3), real PostgreSQL, report per ticket, STOP after each PR.
Finish with docs/team/reports/ROUND-2-REPORT.md and a list of what Round 3 needs from other teams.
```
### 8.3 After a review ("continue") and "resume"
```
Reviewed <TICKET> (PR #<n>). Run STEP 0 again, then continue with the next ticket of the round. Same rules.
```
```
Continue. Read the two plan files and docs/team/D2-PROGRESS.md, run git status and git log --oneline -10, handle any uncommitted work, run STEP 0, then resume from the last report. Same rules.
```
