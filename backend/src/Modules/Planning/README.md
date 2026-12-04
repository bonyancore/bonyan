# Planning module

- Module code: `planning`
- Owner / backup: Amr / Mohamed (see backend ticket list)
- Spec: https://app.notion.com/p/bbb31d37377983c0a52e0102eddd9c13 (Proposal)
- Events published / consumed: none in PLN-201 basic schedule slice

Standard shape:

```
Planning.Contracts/        public: Dtos, Queries, Events (+ JSON schemas), Permissions, ErrorCodes
Planning.Core/             Domain, Application (feature folders + Ports), Integration (Inbound, Outbound, Acl)
Planning.Infrastructure/   Persistence (own schema, DbContext, migrations), ReadModels, Jobs, Adapters
Planning.Api/              HTTP endpoints only, feature folders mirror Core/Application
```

The PLN-201 basic slice adds the Contracts, Core, Infrastructure, API, and Module projects and
registers Planning in the API and Worker hosts. It provides one working schedule per project, activity
and dependency management, cycle prevention, tenant-scoped storage with RLS, project membership and
permission checks, optimistic concurrency, and idempotency for create operations. Activities validate
their work package and zone against Core and reject references from another project or inactive zones.

`ScheduleCalculator` contains the pure CPM calculation logic, but PLN-201 does not expose a calculation
endpoint or recalculate schedules yet. Correct production calculation depends on Core's project
calendar (`ICoreCalendar`, BR-COR-09), which is not implemented in the current Core ticket set. This is
outside the basic PLN-201 slice; a later schedule-calculation change must consume Core's calendar and
must not introduce a second calendar in Planning. The planned/early/late date fields remain unset until
that integration exists.
