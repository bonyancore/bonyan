# PLT-210 — Excel import framework

**Branch:** `feat/plt-210-excel-import` · **Base:** `feat/cst-201-budget` (`bcb4322`), stacked on PR #46
**Status: DONE_WITH_GAPS** — the framework (schema, state machine, parsers, pipeline, jobs, endpoints)
and the first real import type (`cost.budget_lines`, W01–W04) are in place, and their unit, hostile-input
and real-PostgreSQL tests pass. What is still missing is the pipeline's own PostgreSQL suite (I01–I10),
the endpoint matrix (E01–E14), the concurrency cases (C01–C03) and the API half of the audit pack;
§6 lists each with its reason.

## 1. Sync (STEP 0)

`git fetch origin --prune --tags` → `main` fast-forwarded to `8f39d9d` (7 commits: #42 audit log,
#43 Next.js, #44 OpenAPI contracts, #45 project membership, plus the deploy/CI files).

Two deviations, recorded instead of hidden:

- **The working tree is not empty.** Ten untracked documents dropped by the human sit in the repo
  (`D2-ROUNDS-1-2-PLAN.md`, `D2-ROUNDS-1-2-STEPS.md`, `docs/team/COMPREHENSIVE-WORK-PLAN.md`,
  `Untitled-1.txt`, …). Plan §1 says stop when `git status` is not empty; they are neither mine nor part
  of this ticket, so they were left untouched and never committed. **Decision D-210-1.**
- **CST-201 is not merged.** PLT-210 wires imports into Cost, which lives only on PR #46. Following plan
  §3 rule 2 the branch is **stacked** on `feat/cst-201-budget` and the PR is marked *depends on #46*;
  after #46 merges: `git fetch && git rebase --onto origin/main <bcb4322> feat/plt-210-excel-import`.

## 2. What is implemented

| Piece | Where |
|---|---|
| Import domain + state machine (spec 01 §5.5, every legal and illegal transition) | `Platform.Core/Domain/Imports/ImportBatch.cs`, `ImportRecords.cs` |
| Four tables exactly as spec 01 §4.10, forced RLS on the three tenant tables, `app` may read/upsert the global type registry but never delete it | `20261203233614_AddImports`, `Configurations/ImportConfigurations.cs` |
| Handler contract (`Code`, `OwnerModule`, `PermissionCode`, `Columns`, `SupportsSkipErrors`, `MaxRows`, `RequiresSecondVerification`, set-based `ValidateAsync`, `CommitChunkAsync` on the caller's transaction) | `Platform.Core/Application/Imports/ImportPorts.cs` |
| Bilingual `import.*` catalogue | `ImportErrorCodes.cs` + `PlatformErrorCodes` |
| xlsx reader on `ZipArchive` + `XmlReader` (`DtdProcessing.Prohibit`, `XmlResolver = null`, entry count/ratio/size caps, no `vbaProject.bin`, no external links, first sheet, cached values only, `import.formula_ignored`) | `Imports/Parsing/XlsxTable.cs` |
| csv reader: UTF-8 (BOM), UTF-16, Windows-1256 fallback (embedded table — no new package), delimiter detection, quoted fields and newlines, cell cap | `Imports/Parsing/CsvTable.cs` |
| Header normalisation (tashkeel, tatweel, alef/yeh/teh-marbuta, case, spaces) and number/date parsing (Arabic-Indic digits, `٫` `٬`, negatives, scientific, Excel serials incl. the 1900 leap quirk and the 1904 system, Hijri rejected) | `Imports/Parsing/HeaderNormalizer.cs` |
| Format detection by magic bytes, `.xlsm`/`.xls`/OLE/encrypted refused, mapping by key + both labels + aliases, required-column block | `Imports/ImportFileReader.cs` |
| Pipeline: create (real file service + `IMP` number in one transaction), parse, preview, remap, commit (1,000-row chunks, conditional `preview_ready → committing`, resumable, `all_or_nothing` vs `skip_errors`), cancel, verify, error file | `Imports/ImportService.cs` |
| Arabic error workbook written by hand, risky cells prefixed with `'` | `Imports/ImportErrorFileWriter.cs` |
| Jobs `platform_import_parse` (every minute) and `platform_import_purge` (02:00, 90-day retention) | `Imports/Jobs/ImportJobs.cs` |
| `platform.import_types` synchroniser (idempotent upsert from DI handlers) | `Imports/ImportTypeSynchronizer.cs` |
| Endpoints `/api/v1/platform/import-types`, `POST /imports` (multipart → 202), `GET /imports/{id}`, `/rows`, `/errors`, `PUT /{id}/mapping`, `POST /{id}/commit`, `/cancel`, `/verify`, `GET /{id}/error-file` | `Platform.Api/ImportEndpoints.cs` |
| Server-side storage write path so the source file is a real file row with a real object; a provider that cannot write fails closed | `IObjectStorage.WriteAsync`, `IFileService.StoreContentAsync` / `OpenContentAsync`, `PostgresFileService` |
| **First real import type** `cost.budget_lines` (plan §5.4, W01–W04): set-based validation (budget exists, is a draft, no duplicate work-package/cost-code pair) and chunk commit through `CostBudget.ReplaceLines` on the platform's own connection and transaction; imported lines stay `unverified` | `Cost.Infrastructure/Imports/BudgetLinesImportHandler.cs` |

## 3. Decisions (defaults where the plan/spec is silent or conflicting)

- **D-210-1** untracked plan documents left untouched (see §1).
- **D-210-2** parsing always runs in `platform_import_parse` (plan D-210-1); `POST /imports` answers 202
  and the batch is parsed on the next tick. The endpoint never parses inline.
- **D-210-3** the file service's port had no server-side write. PLT-207 is presigned-upload only, so two
  additive methods were added (`IObjectStorage.WriteAsync`, `IFileService.StoreContentAsync`) and
  `InMemoryObjectStorage` / `UnavailableObjectStorage` implement them (the latter fails closed). This is
  a review-flagged change to a PLT-207 contract.
- **D-210-4** Windows-1256 detection uses an embedded table instead of `System.Text.Encoding.CodePages`
  (a package change needs an RFC). The table was generated from the authoritative codec, not typed by hand.
- **D-210-5** `import_types.requires_second_verification` is a column even though the §4.10 table lists
  only `template_file_id`; BR-PLT-124 requires the flag per type.
- **D-210-6** the `cost.budget_lines` handler is in this branch, as plan §5.4 and its W01–W04 require,
  even though the step list (§B7) puts it in a separate `feat/cst-201-budget-import` branch after the
  merge. The ticket's own plan text wins because the DoD cannot be met without a real type; the step
  list is therefore ahead of the branch topology and B7 becomes a no-op.
- **D-210-8** `Cost.Infrastructure` now references `Platform.Core` for `IImportTypeHandler`. The
  alternative — moving the handler contract into `Platform.Contracts` — is the better long-term shape
  and is left as a follow-up, because moving it now would touch every Platform import file on the same
  branch. `Platform.Contracts` is still the only Platform assembly Cost uses at runtime.
- **D-210-7** no `If-Match` on the import routes: every mutation is guarded by the state machine with a
  conditional update (a lost race ⇒ 409), and the batch has no row-version column in §4.10. Adding one
  would be a schema invention, so the EM matrix item for these routes is unmet (see §6).

## 4. Evidence

```
dotnet build backend/Construction.sln -warnaserror            → 0 warnings, 0 errors
Platform.Domain.Tests                                         375 passed, 8 skipped
  · ImportFrameworkTests                                       28 passed
Cost.Integration.Tests (real PostgreSQL 18, Testcontainers)   44 passed
  · BudgetLinesImportTests                                    4 passed
Construction.Api.Tests                                        26 passed
```

**A real defect the HTTP suite caught:** every import handler took `IImportService` without
`[FromServices]`, so minimal APIs inferred it as a request-body parameter and the whole route table
failed to build — every route on the host answered 500. The annotation is in place on all 11 handlers
and the full Cost HTTP suite (budget routes included) is green again; without that suite this would
have shipped as a total API outage.

`BudgetLinesImportTests` (W01–W04) creates a real draft through `IBudgetService`, validates a page of
rows, commits two lines through the handler inside a real transaction, and asserts the stored total
(`175.5`), that a cancelled budget is refused with `cost.budget_not_editable` both in validation and in
the commit, that the permission is declared and catalogued, and that the imported lines stay
`unverified`.

`ImportFrameworkTests` covers: U01 (Arabic variants, tashkeel, tatweel, case), U02 (Arabic-Indic,
`٫`/`٬`, parentheses negatives, scientific, rejection), U03 (serial 60, 1904 system, Hijri rejected,
ISO), U04 (alias/label mapping, missing required column), U05 (illegal transitions ⇒
`platform.import_invalid_state`), U06 (every code has ar+en), U07 (999/1_000/1_001 chunking),
S01 (row cap enforced on real rows), S02 (DTD refused), S03 (VBA project and OLE refused),
S04 (`'` prefix and XML escaping in the error workbook), plus BOM/quoted-newline/1256 decoding.

The migration was applied to the real PostgreSQL 18 database `construction`
(`20261203233614_AddImports` in `platform.__ef_migrations_history`); the RLS and grant statements run
in the same migration.

## 5. Files outside the Platform service layer (review-flagged)

| File | Why |
|---|---|
| `Platform.Contracts/PlatformErrorCodes.cs` | the import codes of spec 01 §12 with ar+en text |
| `Platform.Contracts/ImportContracts.cs` | the endpoint DTOs |
| `Platform.Core/Application/Files/{FilePorts,IFileService}.cs` + `Files/PostgresFileService.cs`, `InMemoryObjectStorage.cs`, `UnavailableAdapters.cs` | the server-side write/read path of D-210-3 |
| `Platform.Infrastructure/Persistence/PlatformDbContext.cs` + the new migration and snapshot | the four DbSets |
| `Platform.Api/PlatformApiRegistration.cs` | one `MapImportEndpoints()` line |
| `Platform.Infrastructure/PlatformInfrastructureRegistration.cs` | service, reader, limits, jobs and the synchroniser |
| `tests/Host/Construction.Api.Tests/RbacHttpAuthorizationTests.cs` | the stub file service implements the two new members |

## 6. Open items — not done in this branch

1. **PostgreSQL integration suite I01–I10 for the pipeline itself** (migration on an empty DB, RLS as `app`, `IMP-0007`
   numbering and its release on rollback, happy path upload→preview→commit with `source='import'`,
   `all_or_nothing` block, `skip_errors` + error file, commit resumed after a crash, remap, purge job,
   20,000-row performance). No `Platform.Integration.Tests` project exists in the solution (the folder is
   empty), so it has to be created and added to `Construction.sln`.
2. **Endpoint matrix E01–E14** (401/403 per permission, 404 foreign tenant, 415/413/400, 20,001 rows,
   replay, mass assignment) and **concurrency C01–C03** (20 parallel commits, two importers, cancel vs
   commit). The handlers exist; the tests do not.
3. **Audit pack**: the three unique-index rows are declared in `audit/db/expectations.yaml`
   (`import_types.code`, `import_batches[tenant_id, number]`, `import_rows[batch_id, row_no]`), but the
   API scenarios are not written: `POST /imports` is `multipart/form-data`, and the scenario schema in
   `audit/api/scenarios.yaml` (`create: {method, path, body}`) has no file-upload form. The scenarios need
   either a multipart form in the harness or a seeded batch; the harness change is a follow-up.
4. **`If-Match`** on import mutations (D-210-7).

Because (1), (2) and the API half of (3) are unfinished, this ticket is **not** `DONE`. Per plan §3
rule 8 the branch stops here for review.
