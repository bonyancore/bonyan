# Procurement module

- Module code: `procurement`
- Owner / backup: see `.github/CODEOWNERS` (fill in)
- Spec: add the Notion link and update `docs/modules/README.md`
- Events published / consumed: see spec 00 section 7
- Tests: `backend/tests/Modules/Procurement`

Standard shape:

```
Procurement.Contracts/        public: Dtos, Queries, Events (+ JSON schemas), Permissions, ErrorCodes
Procurement.Core/             Domain, Application (feature folders + Ports), Integration (Inbound, Outbound, Acl)
Procurement.Infrastructure/   Persistence (own schema, DbContext, migrations), ReadModels, Jobs, Adapters
Procurement.Module/           Host registration and migration discovery
Procurement.Api/              HTTP endpoints only, feature folders mirror Core/Application
```

The first domain slice is implemented in `Procurement.Core/Domain/PurchaseRequests`:
the PurchaseRequest aggregate, item lifecycle, sourcing and budget rules, and duplicate review.
Unit tests are in `backend/tests/Modules/Procurement/Procurement.Domain.Tests`.

The PRC-401 domain slice did not add HTTP endpoints or persistence. PRC-402 adds the persistence
context, migrations, and module registration; HTTP endpoints remain for the API ticket.

The persistence slice introduces `ProcurementDbContext` and maps the current PurchaseRequest aggregate
to `purchase_requests` and `purchase_request_lines` in the `procurement` schema. Both tables use
tenant-scoped query filters, PostgreSQL RLS, audit fields, and `xmin` concurrency tokens.
