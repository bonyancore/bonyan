# CI runbook (PLT-211)

The workflow is `.github/workflows/ci.yml`. It runs on every `pull_request` to `main` and on every
`push` to `main`, with `permissions: contents: read`, a per-ref concurrency group that cancels older
runs, and every third-party action pinned to a full commit SHA.

## 1. The seven jobs = the seven required status checks

| Check (required) | What it proves | Fails when |
|---|---|---|
| `build-and-unit` | the solution compiles with warnings as errors and the database-free tests pass | a compiler/analyzer warning, a failing test |
| `database-tests` | every test (including the live PostgreSQL suites) runs against PostgreSQL 18 with the real `app` / `cc_outbox_dispatcher` roles | a test fails, a database test is skipped, or fewer database tests run than the floor below |
| `quality-gate` | the grep-able clean-code rules of plan §4.2 hold for the changed files, and the gate's own fixtures prove each rule fires | a new violation, or the fixtures stop proving the rules |
| `architecture` | `*.Core` has no EF Core/ASP.NET, modules talk only through `*.Contracts`, shared assemblies reference no module, `IModule.Code` is unique, error codes are prefixed, endpoints carry module metadata | a reflection rule breaks |
| `format` | `dotnet format --verify-no-changes` on the `.cs` files the PR touches | formatting drift in the changed files (repository-wide drift from earlier tickets is listed in §4, it does not block unrelated PRs) |
| `vulnerable-packages` | no direct or transitive NuGet package has a known vulnerability | a vulnerable package is referenced |
| `openapi-and-contracts` | the committed OpenAPI snapshot matches the host, every operation has `summary` + `x-permission`, and every event schema is valid and uses only enforced keywords | an unapproved API change, a missing summary/permission, an invalid or unverifiable schema |

Database-test floor (used by `scripts/ci/assert-no-skipped.py`):

```text
LIVE_DB_MIN: 93
```

Raise this number whenever live-database coverage grows; never lower it to make a run green.

## 2. Reproduce every gate locally

```bash
# build + unit tests
dotnet build backend/Construction.sln -warnaserror
dotnet test  backend/Construction.sln --filter "Category!=Slow"

# database tests (Docker: docker compose up -d, roles applied by deploy/docker/initdb)
docker compose up -d
export LIVE_PG_ENABLED=true INTEGRATION_TESTS_ENABLED=true
export ConnectionStrings__Default="Host=127.0.0.1;Port=5432;Database=construction;Username=app;Password=app_dev_pw"
dotnet test backend/Construction.sln --logger trx --results-directory artifacts/trx
python3 scripts/ci/assert-no-skipped.py artifacts/trx

# quality gate (fixtures + changed files)
bash scripts/tests/run-quality-gate-tests.sh
QUALITY_GATE_BASE=origin/main bash scripts/quality-gate.sh   # the CI mode (diff vs main)
# `--files <list>` is for one-off checks: it scans whatever you pass, including the
# deliberately-bad fixtures under scripts/tests/quality-gate/, so exclude them there.

# architecture rules
dotnet test backend/tests/Architecture.Tests/Architecture.Tests.csproj

# formatting
dotnet format backend/Construction.sln --verify-no-changes

# vulnerable packages
dotnet list backend/Construction.sln package --vulnerable --include-transitive

# OpenAPI contract (regenerates the document from the real host on port 5199)
bash scripts/ci/check-openapi.sh
bash scripts/ci/check-events.sh
```

The scripts resolve Python through `scripts/lib/python.sh`, so they work both on a runner
(`python3`) and on Git Bash for Windows, where `python3` is a Microsoft Store stub.

## 3. Deliberate API change

1. Change the endpoint.
2. Regenerate the snapshot: `bash scripts/ci/generate-openapi.sh`.
3. Review the diff in the PR (paths, methods, `x-permission`, request/response schemas).
4. A maintainer sets the repository variable `API_CHANGE_APPROVED=true` for the run, or re-runs the
   check with it set. The check prints a warning when the override is used, so the approval is
   visible in the log.
5. Commit the regenerated `contracts/openapi/construction.v1.json` with the code change.

## 4. Baselines that are already red on `main`

`main` carries formatting drift from earlier tickets (measured on a clean LF checkout of the
branch base): `Core.Contracts/ErrorCodes.cs` and `Core.Contracts/Permissions.cs` (whitespace),
`Core.Infrastructure/Persistence/Configurations/CostCodeConfiguration.cs` (whitespace),
`Core.Core/Application/Ports/IProjectService.cs` and `IWorkPackageService.cs` (final newline).
These belong to the Core module owner (D3). The `format` job therefore verifies the files the PR
touches, and a PR that fixes drift elsewhere is welcome but not required.

Windows note: a working copy checked out before `.gitattributes` landed still has CRLF on disk, so
`dotnet format` reports ~50 000 `ENDOFLINE` errors locally while the index is 100 % LF. Verify with
`git ls-files --eol` (expect `i/lf`) before treating those as real; CI checks out LF.

## 5. Quality-gate allowlist policy

`scripts/quality-gate.allowlist` holds **one line per pre-existing violation**, format
`path|rule|reason`. It records debt found on `main`; it never approves new code. A new violation
must be fixed. Remove an entry in the same PR that fixes the violation.

## 6. Branch protection (a human does this; files cannot)

On `main`, enable:

1. Require a pull request before merging.
2. Require at least 1 approval and a code-owner review (`.github/CODEOWNERS`).
3. Require the seven checks above (`build-and-unit`, `database-tests`, `quality-gate`,
   `architecture`, `format`, `vulnerable-packages`, `openapi-and-contracts`).
4. **Require branches to be up to date before merging** — this is what prevents the stale-branch
   conflicts seen on PRs #19–#22.
5. Dismiss stale approvals when new commits are pushed.
6. Block force-pushes and branch deletion.
7. Do not add repository secrets for forks: the workflow needs none.

## 7. When a gate is red

| Symptom | First thing to check |
|---|---|
| `database-tests` skipped everything | `LIVE_PG_ENABLED` / `INTEGRATION_TESTS_ENABLED` not exported, or the `postgres` service did not become healthy |
| `database-tests` reports "fewer tests than floor" | a suite stopped being discovered; do not lower `LIVE_DB_MIN` |
| `quality-gate` flags a file you did not write | it is debt on the base branch: fix it or add an allowlist line with a reason |
| `openapi-and-contracts` diff | the snapshot is stale, or the change needs `API_CHANGE_APPROVED=true` |
| `architecture` fails on a new module | the module must expose `*ErrorCodes` with its own prefix and tag endpoints with `ModuleCodeEndpointMetadata` |
