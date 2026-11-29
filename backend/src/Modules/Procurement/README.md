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
Procurement.Api/              HTTP endpoints only, feature folders mirror Core/Application
```

The first domain slice is implemented in `Procurement.Core/Domain/PurchaseRequests`:
the PurchaseRequest aggregate, item lifecycle, sourcing and budget rules, and duplicate review.
Unit tests are in `backend/tests/Modules/Procurement/Procurement.Domain.Tests`.

This slice does not add HTTP endpoints, API wiring, or a persistence DbContext/migration.
