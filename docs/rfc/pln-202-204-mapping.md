# Planning PLN-202 to PLN-204: implementation mapping

Base: `origin/main` `91d30fc`, fetched 2026-12-05. The ticket list calls these working-index IDs; API areas map to E2, E3 and the daily-report section of E4. The module specification is a proposal; the ticket list calls the release-one slice thin and says L tickets over five days should be split. Sources: [ticket list](https://app.notion.com/p/2cf31d3737798285b4f78170f83c37bf), [Planning specification](https://app.notion.com/p/bbb31d37377983c0a52e0102eddd9c13), [architecture](https://app.notion.com/p/58e31d37377982cd822881b3788813fd).

## Existing foundation

PLN-201 supplies `Schedule`, `Activity`, project-scoped permissions, `PlanningDbContext` and schema, tenant RLS and API/Worker module registration. `IWorkPackageDirectory.ExistsInProjectAsync` checks membership and excludes archived WPs; it does not return their progress method or distinguish active from planned. Platform supplies idempotency and transactional outbox infrastructure. The existing Planning calendar is an unimplemented port. Cost budget approved/revised events exist, but the per-WP budget-status query does not. Procurement has manual purchase requests, but no confirmed-site-request consumer.

## PLN-202 — Progress recording and verification (PLN-E2)

**Inputs:** a non-deleted activity with WP, planned quantity/unit, the WP's `quantity`, `stage` or `milestone` method, actor, entry date and method-specific data. Extend Core's public WP query to supply status and method; do not use another module's DbContext. **Outputs:** recorded and verified entries, separate reported and verified results, verification/rejection, versioned `planning.progress.verified.v1` in the same transaction and public schema. Expose create/list/detail/verify/reject and queue endpoints, with idempotency on create, project authorization, concurrency and tenant isolation.

**Rules:** prevent self verification absent a defined exception; reject future dates, invalid quantities/units or method mismatches; calculate quantities server side; allow corrections only through an explicit auditable action. The broader E2 specifies stages, progress configuration, correction, rollups, photos and verified-quantity queries. These are not present in current code and need implementation or explicitly tracked follow-up; do not present a subset as full E2. Mandatory photos require configured Platform object storage and scanner.

## PLN-203 — Site requests: create and confirm (PLN-E3)

**Inputs:** project, eligible WP, optional activity and zone, type, required date, lines with positive quantities and units, free text or material ID, client request ID and actor. **Outputs:** draft/submitted/confirmed/rejected/returned/cancelled lifecycle, line adjustments, immutable confirmed requests, and `planning.site_request.confirmed.v1` schema and transactional outbox publisher. Prevent self-confirmation, enforce project permissions and idempotency.

Planning owns the published event contract. On 2026-12-05 the owner chose for Planning to send the currency, per-line cost code and estimated unit price in the confirmed event to support PRC-404. This extends the proposed specification payload and introduces sensitive price data: restrict price visibility by authorization and coordinate the exact contract with the Procurement consumer. PRC-404 is not a prerequisite to publish the event but is required to prove the cross-module flow. The Cost budget-status query is absent; `unknown` may be represented honestly until the query is provided, without claiming that the over-budget guard is enforced. Material master COR-108, image providers and PO/receipt feedback are conditional on the accepted scope.

## PLN-204 — Daily reports, text form only (PLN-E4)

**Inputs:** project/date, weather, manpower or work-stopped reason, equipment, deliveries, quantities, visitors and notes. **Outputs:** one report per project/day, draft/edit/submit/review/return/reopen lifecycle and the submitted event. Enforce required fields and project authorization. No photo or external weather provider is needed for text-only scope. Under BR-PLN-83, submitting quantity lines creates PLN-202 entries via its normal validation and in the same operation; schedule this integration after PLN-202 and keep failed submissions atomic. The specification lists a business question on per-zone reports; default proposal is one report per project/day.

## Sequence and readiness

1. Define the progress and site-request event contracts and the Core query required for progress. Agree PRC-404 event mapping; teams can build producer and consumer in parallel.
2. Implement PLN-202 domain, persistence, endpoints and outbox event; then implement PLN-204 quantity-line integration using the same service.
3. Implement PLN-203 independently, with optional activity reference validation. Do not claim Procurement integration complete until PRC-404 and field mapping exist.
4. Include tenant RLS, access control, migrations, concurrency, Arabic/English error codes, and domain/integration/contract checks for each slice. Platform numbering requires an approved `.Contracts` port. Confirm the scope of photos, stage/rollup behavior and budget-status enforcement before declaring all of E2/E3 done.

The underlying `main` solution built with zero errors after restore on 2026-12-05; this does not validate the not-yet-written ticket code.

## Implementation checkpoint — `planning-202-204-implementation`

This branch is based on fetched `origin/main` at `91d30fc`. It now contains a Release 1 implementation slice for the three thin tickets, plus migrations and tests. The detailed proposal is broader than the ticket list; the following items are still outside this slice and must not be treated as completed:

- **PLN-202:** create/list/detail/verification queue/verify/reject for quantity, milestone and configured stage progress; separate reported and verified values; activity, work-package and project rollups; transactional `planning.progress.verified.v1`; tenant RLS. Stage weights must total 100 and freeze after the first entry. Corrections, bulk verify, progress configuration such as `allowOver100`, stage replacement after progress, photos/file scanning, and progress-recorded event/query are not implemented.
- **PLN-203:** site request lifecycle, confirmation event and schema, including currency, cost code and estimated unit price selected by Omar; price is omitted from API responses without `procurement.price.view`. Budget status currently remains `unknown`; no Cost budget guard or PRC-404 consumer is implemented, so the cross-module draft-PR flow still needs Procurement's handler and contract alignment.
- **PLN-204:** text-only daily report create/edit/submit/review/return, unique project/day, late cutoff and transactional submitted event. Structured manpower/equipment/delivery/quantity/blocker/photo records, progress-entry creation on submission (BR-PLN-83), scheduled lock and reopen are not implemented.

Validation on this branch: full `Construction.sln` build succeeded with 0 warnings/errors; Planning domain tests passed 11/11; PostgreSQL/Testcontainers integration tests passed 5/5, including stage-weight calculation and stage-configuration freeze. These checks cover this implementation slice, not the missing proposal items or Procurement end-to-end flow.
