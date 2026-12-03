# PLT-211 — CI/CD gates · Status: DONE_WITH_GAPS

Branch: `feat/plt-211-ci-gates` · PR: not opened yet (the branch is local) · Base: `origin/main` @
`796aba8` (fetched 2026-12-03) · Depends on: none

## 1. Sync evidence (STEP 0)

- Working copy was **dirty** on `feat/plt-211-ci-gates`: the in-progress PLT-211 work (`scripts/`,
  `Architecture.Tests`, the sln change, `.gitattributes`, the outbox-dispatcher grant migration). It
  was committed in slices on the ticket branch and the branch was rebased onto `origin/main`
  (`git rebase origin/main` → 5 commits, no conflicts). `origin/main` moved once more during the
  session (`COR-105` #38 → `COR-106` #39 → zone-test fix #40); the branch is now based on
  `796aba8`.
- `git log --oneline -15` on `origin/main` (at STEP 0): `bfe205a` COR-105 · `790e791` COR-104 merge
  fix · `fa89a02` COR-104 zones · `b6bed27` COR-103 projects/WP · `a8f2b8c` COR-102 · `86f79d1`
  integration docs · `88eff82` tenancy/permissions · `d36b7b6` PRC-403 · `b570d56` PRC-402 ·
  `dd76997` PLT-107 · `6bf45a2` PRC-401 · `61d0487` COR-101 · `53d9508` scaffold · `486089d`
  identity · `c923ffa` PLT-209.
- PLT-205…209 and PLT-107 are present (`6a946ca`, `f40696b`, `952f17d`, `74ede21`, `c923ffa`,
  `dd76997`).
- `dotnet --version` = 10.0.401 (matches `backend/global.json`).
- **Specs:** there is no `PREF/` and no `docs/specs/` in this working copy. Requirement source is
  Part A of `docs/team/D2-ROUNDS-1-2-STEPS.md` (plan §5.1 plus the verbatim spec-01 §7/§12 excerpts).
  No rule in this ticket depends on a spec that the digest lacks.
- **PostgreSQL:** available. Docker engine started, `postgres:18` healthy on 5432 with the `app` and
  `cc_outbox_dispatcher` roles and all module schemas from `deploy/docker/initdb/01-roles-schemas.sql`.
  `D2_TEST_PG` is unset and **no code reads it**; the live suites gate on `LIVE_PG_ENABLED` /
  `INTEGRATION_TESTS_ENABLED` and `ConnectionStrings__Default` (decision D-211-1).

## 2. What was built

Seven CI jobs that fail a pull request for: a warning-as-error build, a failing or **skipped**
database test, a new clean-code violation, a broken module boundary, formatting drift, a vulnerable
package, or an unapproved/undocumented API or event change. Supporting it: a grep quality gate with
per-rule fixtures and an allowlist of the debt already on `main`, reflection architecture rules, an
OpenAPI snapshot generated from the real host with `x-permission` on every operation, event-schema
validation restricted to the keywords the platform validator enforces, a runbook that names the
required checks and the branch-protection steps, and Dependabot plus a PR template that asks for the
report file, the gates and the security checklist.

## 3. Spec rules covered

| Rule / section | Source | Implemented in | Evidence |
|---|---|---|---|
| Plan §4.2 clean-code rules become a CI gate (changed files only, allowlist = debt) | plan §4.2 + T-211-U01 | `scripts/quality-gate.sh`, `scripts/quality-gate.allowlist`, `scripts/tests/run-quality-gate-tests.sh` | `run-quality-gate-tests.sh` → 13 rules fire, clean passes, allowlist suppresses, diff mode scans 2 changed files |
| Plan §5.1 job 1 `build-and-unit` | plan §5.1 | `.github/workflows/ci.yml` | workflow lint passes; local reproduction green |
| Plan §5.1 job 2 `database-tests` with real PostgreSQL 18 and "fail if any database test is skipped" | plan §5.1 + T-211-G02 | `ci.yml` (`services: postgres:18`, `01-roles-schemas.sql`, `D2_TEST_PG`), `scripts/ci/assert-no-skipped.py` | 93 live-database tests executed, 0 skipped; `assert-no-skipped.py` exit 0 |
| Plan §5.1 architecture rules (no new package) | plan §5.1 + steps B1.6 | `backend/tests/Architecture.Tests/` | 6/6 pass |
| Plan §5.1 OpenAPI snapshot + checker, `summary` and `x-permission` required | plan §5.1 + steps B1.7 | `scripts/ci/generate-openapi.sh`, `check-openapi.sh`, `check_openapi_rules.py`, `contracts/openapi/construction.v1.json` | 91 operations, 0 missing `x-permission`, 0 missing `summary` |
| Steps B1.8 event-schema gate (naming + only supported keywords) | steps B1.8 | `scripts/ci/check-events.sh`, `check_events.py` | passes over `contracts/events` (0 schemas today) |
| Plan §5.1 workflow hardening (`permissions: contents: read`, SHA-pinned actions, no `pull_request_target`, no `github.event.*` in `run:`, concurrency, timeouts) | plan §5.1 + T-211-S01 | `.github/workflows/ci.yml` | manual review + `actionlint` 1.7.7 (exit 0) |
| Plan §5.1 dependabot, PR template, CODEOWNERS, runbook | plan §5.1 | `.github/dependabot.yml`, `.github/pull_request_template.md`, `.github/CODEOWNERS`, `docs/runbooks/ci.md` | files reviewed; branch-protection steps written for the human |
| Plan §5.1 format gate, without reformatting other teams' modules | plan §5.1 + §3 rule 5 | `ci.yml` (`format` job, `--include` of the changed `.cs` files) | verified on a clean LF checkout: 0 errors in the branch's files; repo-wide drift recorded as G-211-7 |
| Discovery rule of steps B1.6: "every public endpoint group carries module-code metadata" | steps B1.6 | metadata added to the six Platform groups + the outbox lag route; `Platform.Api.csproj` now references `Construction.Modules` | `Every_module_endpoint_carries_ModuleCodeEndpointMetadata` passes for all 91 operations |

**Relied on digest:** none of the rules implemented here come from a Notion-only source; this ticket
is defined entirely by the plan and the steps file.

## 4. Real wiring evidence

| Piece | Real artefact used | Evidence |
|---|---|---|
| the real host and its route table | `dotnet …/Construction.Api.dll` in Development, `/openapi/v1.json` | 91 operations generated; snapshot committed |
| the real authorization policies | `IAuthorizeData.Policy` on each endpoint (e.g. `core.project.create`, `platform.outbox.manage`) | `x-permission` derived centrally, no hand-written duplicates |
| the real PostgreSQL 18 + init script | `deploy/docker/initdb/01-roles-schemas.sql` applied to the compose database | roles `app`, `cc_outbox_dispatcher` and all module schemas present; 93 live tests executed |
| the real test suites | 10 test projects, live PostgreSQL enabled | 1115 passed / 0 failed / 0 skipped |
| the real OpenAPI document model | `Microsoft.AspNetCore.OpenApi` operation transformer in the existing host | `BearerSecuritySchemeTransformer` + new `PermissionOperationTransformer` registered in `Program.cs` |

No fake, stub or in-memory substitute was added by this ticket.

## 5. Files changed

Own scope: `.github/workflows/ci.yml`, `.github/dependabot.yml`, `.github/pull_request_template.md`,
`.github/CODEOWNERS`, `scripts/**` (quality gate, allowlist, fixtures, `ci/`, `lib/`),
`backend/tests/Architecture.Tests/**`, `contracts/openapi/construction.v1.json`, `docs/runbooks/ci.md`,
this report, `docs/team/D2-PROGRESS.md`, the two plan files under `docs/team/`.

**Review-flagged** (each minimal, each listed with why):

| File | Why |
|---|---|
| `backend/src/Host/Construction.Api/Program.cs` | registers the operation transformer and adds the missing `/health` summary |
| `backend/src/Host/Construction.Api/PermissionOperationTransformer.cs` (new) | publishes `x-permission`; 40 lines, no business logic |
| `backend/Construction.sln` | adds `Architecture.Tests` and the missing `Procurement.Contracts`/`Procurement.Api` entries so the solution builds every assembly the architecture rules inspect |
| `backend/src/Modules/Platform/Platform.Api/*` (7 files) + `Platform.Api.csproj` | one `.WithMetadata(ModuleCodeEndpointMetadata("platform"))` per group, four missing summaries, and a ProjectReference to the shared `Construction.Modules` assembly |
| `.github/**`, `contracts/**`, `docs/runbooks/ci.md` | the ticket's deliverables |

Not touched: `Directory.Packages.props`, any other module (Core, Procurement, …), `deploy/**`,
`backend/global.json`.

## 6. Tests

| | Before (baseline `origin/main` @ `790e791`) | After (this branch @ `796aba8` + PLT-211) |
|---|---|---|
| build `-warnaserror` | 0 warnings / 0 errors | 0 warnings / 0 errors |
| suites | 10 | 10 (+1 project: Architecture.Tests) |
| passed | 980 | **1115** |
| failed | 1 (`Core.Integration.Tests.WorkPackageIntegrationTest`) | **0** (fixed upstream by #40) |
| skipped | 0 | **0** |
| live-database tests executed | not measured | **93** |

**Re-verified at HEAD `ca305e9`** (after the `CHARSET` and final-newline fixes, with the database up):
full solution **1115 passed / 0 failed / 0 skipped**, `assert-no-skipped.py` **93 live-database tests
executed / 0 skipped**, `quality-gate.sh` in CI mode (diff vs `origin/main`) **0 violations across
53 changed files**, gate fixtures **pass**, `check-openapi.sh` **91 operations**, `check-events.sh`
**pass**, `dotnet format --include <12 changed .cs>` on a clean LF checkout **0 errors**, `actionlint`
**clean**.

Commands to reproduce (all run in this session):

```bash
dotnet build backend/Construction.sln -warnaserror
docker compose up -d
LIVE_PG_ENABLED=true INTEGRATION_TESTS_ENABLED=true \
  ConnectionStrings__Default="Host=127.0.0.1;Port=5432;Database=construction;Username=app;Password=app_dev_pw" \
  dotnet test backend/Construction.sln --logger trx --results-directory artifacts/trx
python3 scripts/ci/assert-no-skipped.py artifacts/trx
bash scripts/tests/run-quality-gate-tests.sh
bash scripts/ci/check-openapi.sh
bash scripts/ci/check-events.sh
dotnet test backend/tests/Architecture.Tests/Architecture.Tests.csproj
```

Audit pack: no new scenarios — PLT-211 changes no endpoint behaviour, so `audit/api/scenarios.yaml`
and `audit/db/expectations.yaml` are unchanged (the OpenAPI snapshot is the new concurrency-free
contract record).

## 7. Case catalogue (plan §4.4)

| Group | Result |
|---|---|
| Input | n/a — no new endpoint. Hostile input is covered by the existing suites; the gate scripts treat arguments as text (no `eval`) |
| Numbers/money | n/a (no money logic) |
| Dates/time | n/a |
| State | n/a (no state machine) |
| Concurrency | CI: `concurrency.cancel-in-progress` cancels an older run of the same ref; the quality-gate diff is computed against the PR base |
| Failure | `generate-openapi.sh` stops the host on every path (trap), including when it never becomes healthy; `assert-no-skipped.py` fails on missing results or invalid TRX |
| Data volume | gate scans only changed files; OpenAPI generation handles the full 91-operation document |
| Security | no secret in the workflow; `permissions: contents: read`; fork PRs need no secret; no `pull_request_target`; actions SHA-pinned |
| Compatibility | snapshot diff makes API changes deliberate; events gate restricts schemas to the validator's keywords |
| i18n | n/a (no user-facing text added) |
| Idempotency/ordering | n/a |

## 8. Security checklist (plan §4.3)

| # | Control | Status |
|---|---|---|
| 1 | object-level authorization | n/a here; every existing route keeps its policy, now published as `x-permission` |
| 2 | authentication | no anonymous endpoint added; the four existing anonymous auth routes are explicit (`x-permission: anonymous`) |
| 3 | object-property authorization | n/a (no request DTO changed) |
| 4 | resource consumption | each job has `timeout-minutes`; OpenAPI download capped (60 s) |
| 5 | function-level authorization | `x-permission` makes each action's permission reviewable in the diff |
| 6 | sensitive business flows | n/a |
| 7 | SSRF | no server-side fetch of user URLs; the only fetch is `127.0.0.1` loopback |
| 8 | misconfiguration | read-only `GITHUB_TOKEN`, SHA-pinned actions, no secrets, no stack traces in artefacts |
| 9 | inventory | the gate fails when an operation lacks `x-permission` or `summary` |
| 10 | unsafe files/APIs | event schemas are validated against the enforced keyword set |

## 9. Clean-code gates

- `dotnet build backend/Construction.sln -warnaserror` → 0 warnings, 0 errors.
- `bash scripts/tests/run-quality-gate-tests.sh` → all fixtures pass.
- `bash scripts/quality-gate.sh --files <12 changed .cs/.csproj>` → 0 violations.
- `actionlint` 1.7.7 (checksum `7f12f1801bca3d480d67aaf7774f4c2a6359a3ca8eebe382c95c10c9704aa731`
  verified against the release checksums) → no findings on `ci.yml`.
- `dotnet format <solution> --verify-no-changes --include <the 11 .cs files this branch touches>`, run
  on a **clean LF clone** of the branch: 0 errors. Two real defects were fixed to get there: the UTF-8
  BOM on `Platform.Contracts/Class1.cs` (`CHARSET`) and a missing final newline in
  `Platform.Api/Endpoints/RbacEndpoints.cs` (`FINALNEWLINE`).
- `dotnet list <solution> package --vulnerable --include-transitive`: no vulnerable package in any of
  the 15 projects.
- No `TODO`/`FIXME`, no `#pragma warning disable`, no `Thread.Sleep`, no `Console.Write` in the
  added C#.

## 10. Decisions taken

| # | Decision | Alternative | Who confirms |
|---|---|---|---|
| D-211-1 | The live-database gate is `LIVE_PG_ENABLED` / `INTEGRATION_TESTS_ENABLED` + `ConnectionStrings__Default`, because no code reads `D2_TEST_PG`. CI exports `D2_TEST_PG` **as well** so the plan's wording holds | add a `D2_TEST_PG` reader to the fixtures | architect |
| D-211-2 | `x-permission` is derived in one operation transformer from the endpoint's `AuthorizeAttribute.Policy`; `AllowAnonymous` → `anonymous`; bare `RequireAuthorization()` → `authenticated` | annotate all 91 endpoints by hand | architect |
| D-211-3 | `Platform.Api` references the shared `Construction.Modules` assembly (as `Core.Api` already does) for `ModuleCodeEndpointMetadata` | duplicate the record | architect |
| D-211-4 | The solution now builds `Procurement.Contracts`/`Procurement.Api` (they were missing from the sln) so the architecture rules inspect real assemblies | reference the DLLs directly | architect |
| D-211-5 | Database-test floor `LIVE_DB_MIN: 93` (measured), parsed by `assert-no-skipped.py` | none | D2 |
| D-211-6 | An API change needs the repository variable `API_CHANGE_APPROVED=true`; the job prints a warning when it is used | compare only `paths` | architect |
| D-211-7 | `contracts/events` is empty today, so the event gate passes vacuously and prints the count; CST-206 makes it bite | keep sample schemas | architect |
| D-211-8 | The `format` job checks only the `.cs` files the PR changes (`dotnet format --include`), because `main` itself is not format-clean and plan §3 rule 5 forbids editing other teams' modules. The quality-gate fixtures are excluded (deliberately malformed) | reformat the whole repository in a separate commit | architect |

## 11. Gaps and risks

| # | Gap | Impact | Owner |
|---|---|---|---|
| G-211-1 | **T-211-G01 not proven**: the workflow has never run on GitHub (branch is local, no PR opened) | the first real proof of the gates is the PR's own run | D2 after push |
| G-211-2 | **T-211-G02 not proven**: the negative branches that break each gate and capture the failing run URL were not created | the gates are proven locally only | D2 after push |
| G-211-3 | `scripts/quality-gate.sh --all` (full-repo baseline) could not finish on Git Bash for Windows: MSYS ran out of process slots (`fork: retry: Resource temporarily unavailable`) because the script forks ~14 greps per file. The allowlist was therefore built from the recorded baseline, and the gate is only exercised in diff mode locally | the full-repo sweep is untested on Windows; it is a Linux-only CI path | D2/architect — consider batching greps if Windows runs are needed |
| G-211-4 | Dependabot config, CODEOWNERS handles and branch protection are not testable from the repository; handles are placeholders (`@architect`, `@D2`, `@D1`…) | a human must set the real handles and switch on the seven required checks | human |
| G-211-5 | The `openapi-and-contracts` job depends on a repository variable; if a maintainer never sets it, a deliberate API change stays red | documented in `docs/runbooks/ci.md` §3 | architect |
| G-211-6 | Pre-existing debt is allow-listed (79 entries) rather than fixed; each line is recorded as debt with a reason | the gate cannot regress, but the debt remains | owners of each file |
| G-211-9 | The `format` job's changed-file scoping was hardened after review: a `grep -v` that exits 1 aborted the step under `bash -e` before its own empty-set guard (any docs-only PR would have gone red), an absent or all-zero `BASE_SHA` produced `fatal: bad revision ''`, and the two-dot diff could pull in files the PR never touched when the base branch moved forward. Now: absent/zero/unresolvable base **fails loudly**, the diff is three-dot, and only the deliberately malformed fixtures are excluded. **Proven locally** by running the step body extracted verbatim from `ci.yml` through five scenarios; **not yet proven on GitHub** (needs the first real run of this workflow) | until GitHub has run it, the scoping is verified only locally | the first green `format` run closes it |
| G-211-8 | Local-only pitfall: `scripts/quality-gate.sh --files <every changed file>` reports the gate's own deliberately-bad fixtures (14 hits) because the fixture exclusion applies to diff/all scans, which is what CI runs. Use the CI mode (`QUALITY_GATE_BASE=origin/main bash scripts/quality-gate.sh`) or exclude `scripts/tests/quality-gate/` | a reviewer can mis-read a local run as a gate failure | documented in the runbook |
| G-211-7 | **`main` is not format-clean**: on a clean LF checkout `dotnet format --verify-no-changes` reports 135 `WHITESPACE` and 7 `FINALNEWLINE` errors, all in Core files from COR-105/COR-106 (`Core.Contracts/ErrorCodes.cs`, `Permissions.cs`, `CostCodeConfiguration.cs`, `IProjectService.cs`, `IWorkPackageService.cs`, …). The gate is therefore scoped to changed files | nobody can run a whole-repo format check yet; the Core owner should reformat | D3, then flip the job to whole-solution |

### 11.1 Format gate scoping — what is proven where

The step body was extracted verbatim from `.github/workflows/ci.yml` and executed with `bash -e`
(the runner's shell) against a pristine LF clone, so these results are the step's own logic:

| scenario | local evidence | needs GitHub CI |
|---|---|---|
| PR changes C# files | 12 files listed, `dotnet format` exit **0** | the same on ubuntu-latest |
| PR changes no C# file (docs/scripts only) | `No C# files changed`, exit **0**; the previous form of the step exits **1** on the same tree, which is the defect that was fixed | — |
| changed C# file carries drift | exit **2** with `error WHITESPACE` on `Program.cs(10,24)`, still listing exactly 12 files | — |
| empty / all-zero base | exit **1** with `::error::cannot determine the base revision…` | — |
| base SHA not in the checkout | exit **1** with `::error::base revision … is not in this checkout (fetch-depth: 0 is required)` | — |
| base advanced past the branch point | three-dot diff lists 0 C# files; the two-dot form lists `Core.Contracts/ErrorCodes.cs`, i.e. a file the change never touched | — |
| fork PR / merge-ref checkout | reasoned only (base is an ancestor of the merge ref, `contents: read`, no secrets) | **not tested** — needs a fork PR |

## 12. How to review

1. `git log --oneline origin/main..HEAD` — six commits: scripts, architecture, OpenAPI, CI, snapshot,
   docs.
2. Read `.github/workflows/ci.yml` top to bottom: the seven job names, the SHA pins, and the
   `permissions`/`concurrency`/`env` blocks.
3. Run `bash scripts/tests/run-quality-gate-tests.sh` (fast, no database) and `bash scripts/ci/check-openapi.sh`
   (starts the host on 5199).
4. Skim `backend/tests/Architecture.Tests/ArchitectureRulesTests.cs` and the one-line metadata changes
   in `Platform.Api`.
5. Check `docs/runbooks/ci.md` §5 against the repository settings and set the seven checks as
   required.

## 13. Next action

Push `feat/plt-211-ci-gates`, open the PR (body = this report), then prove **T-211-G01** (green run
on the PR) and **T-211-G02** (one throw-away branch per gate with the failing run URL). After merge,
drop the `ci-negative/*` branches and start **CST-201** from the new `origin/main`.
