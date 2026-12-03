## What and why

<!-- One or two sentences. Link the ticket (e.g. `PLT-211`, `CST-201`). -->

## Traceability

- Ticket: <!-- PLT-### / CST-### -->
- Report file: <!-- docs/team/reports/<TICKET>-REPORT.md, committed on this branch -->
- Depends on: <!-- #PR or "none" -->
- Branch is based on the latest `origin/main` (`git fetch && git rebase origin/main` before review): [ ]

## Definition of Done
- [ ] Code reviewed and merged via PR
- [ ] Unit and integration tests pass (live PostgreSQL suites included, none skipped)
- [ ] Tenant-isolation tests extended (if data access changed)
- [ ] OpenAPI diff reviewed (`bash scripts/ci/check-openapi.sh`); every operation has `summary` and `x-permission`
- [ ] Events have JSON schemas and contract tests (`bash scripts/ci/check-events.sh`)
- [ ] Migrations apply from empty and from the previous release
- [ ] Audit and permissions verified
- [ ] Error codes added to the message catalogue (ar and en)
- [ ] Logs and metrics added
- [ ] Docs updated
- [ ] Demo against the golden project (if numbers are involved)

## Gates (all seven are required checks)

- [ ] `build-and-unit`
- [ ] `database-tests`
- [ ] `quality-gate`
- [ ] `architecture`
- [ ] `format`
- [ ] `vulnerable-packages`
- [ ] `openapi-and-contracts`

## Security checklist (OWASP API Top 10)

- [ ] 1 object-level authorization (foreign tenant/project ⇒ 404, tested as tenant B)
- [ ] 2 authentication (no new anonymous endpoint; 401 tested)
- [ ] 3 object-property authorization (no server-owned fields in request DTOs; mass-assignment tested)
- [ ] 4 resource consumption (page/row/size caps, rate limits)
- [ ] 5 function-level authorization (separate permission per action, SoD in the domain)
- [ ] 6 sensitive business flows (reason + audit + idempotency/conditional update)
- [ ] 7 SSRF (no server-side fetch of user URLs)
- [ ] 8 configuration (no secrets in repo/logs, minimal workflow permissions)
- [ ] 9 inventory (every operation in OpenAPI with `x-permission`)
- [ ] 10 unsafe files/APIs (uploads and events treated as hostile)

## Review-flagged files touched
<!-- backend/src/Shared/**, backend/src/Host/**, backend/Construction.sln, contracts/**, deploy/**,
     .github/**, docker-compose.yml, docs/adr/** — say why. -->
