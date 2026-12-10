# CSH-201 — Cash Flow: Receivables & Payables

**Branch:** `feat/csh-201-receivables-payables` · **Base:** `origin/main` (`b430fde`)  
**Status: DONE**

---

## 1. What was built (Spec 10 §2)

| Layer | Files | What |
|---|---|---|
| **Contracts** | `CashPermissions.cs`, `CashErrorCodes.cs`, `Dtos/ReceivableDto.cs`, `Dtos/PayableDto.cs` | Public API surface |
| **Domain** | `Receivable.cs`, `Payable.cs` | Aggregates with business rules |
| **Ports** | `IReceivableRepository.cs`, `IPayableRepository.cs` | Infrastructure contracts |
| **Migration** | `20261210100000_InitialCash.cs` | `cash.receivables` + `cash.payables` tables |
| **Repositories** | `ReceivableRepository.cs`, `PayableRepository.cs` | EF Core implementations |
| **Consumer** | `SupplierInvoicePostedConsumer.cs` | PRC-410 → payable outflow |
| **API** | `CashApiRegistration.cs` | REST endpoints |
| **Module** | `CashModule.cs` | Registered in `AppModules.cs` |

---

## 2. Schema (Spec 10 §2 + Spec 00 §3.2)

### `cash.receivables`
| Column | Type | Notes |
|---|---|---|
| `id` | UUID PK | |
| `tenant_id` | UUID | RLS enforced |
| `project_id` | UUID | |
| `source_type` | TEXT | payment_cert, retention_release, … |
| `source_id` | UUID | UNIQUE per (tenant, source_id, source_type) |
| `expected_date` | DATE | |
| `amount_base` | NUMERIC(18,4) | Base currency |
| `probability_pct` | INT 0–100 | |
| `confidence` | TEXT | high (≥80%), medium (50–79%), low (<50%) |
| `received` | BOOLEAN | |
| `received_date` / `received_amount_base` | | Set on MarkReceived |
| `created_by`, `updated_by`, `row_version` | | Spec 00 §3.2 |

### `cash.payables`
| Column | Type | Notes |
|---|---|---|
| `source_type` | TEXT | supplier_invoice, subcontract, payroll |
| `due_date` | DATE | |
| `priority` | INT 1–5 | Calculated: ≤7 days=1 (urgent), >60 days=5 |
| `paid` | BOOLEAN | |
| `paid_date` / `paid_amount_base` | | Set on MarkPaid |

Both tables: forced RLS (`tenant_id = current_setting('app.tenant_id', true)::uuid`), indexes on `(tenant, project, date)`.

---

## 3. Business Rules (domain)

| Rule | Implemented |
|---|---|
| `probability_pct` 0–100 | ✅ `DomainRuleViolation(cash.invalid_probability)` |
| `priority` 1–5 | ✅ `DomainRuleViolation(cash.invalid_priority)` |
| Confidence auto-classified | ✅ `high/medium/low` from probability |
| Priority auto-calculated | ✅ From due date + clock |
| MarkReceived idempotency | ✅ Rejects if already received |
| MarkPaid idempotency | ✅ Rejects if already paid |
| `row_version` increments | ✅ On every state change |

---

## 4. Event Consumer

`SupplierInvoicePostedConsumer` (`procurement.supplier_invoice.posted.v1` / PRC-410):
- Creates a `Payable` with priority calculated from `DueDate`
- Idempotent via `uq_payables_tenant_source` UNIQUE constraint
- Extends `IdempotentConsumer<SupplierInvoicePostedV1>`

**Pending (dependency not yet merged):**
- `PaymentCertificateIssuedConsumer` (CON-105) — Contracts module events not yet available.

---

## 5. REST API

| Endpoint | Permission | Notes |
|---|---|---|
| `GET /api/v1/cash/receivables` | `cash.receivable.view` | Filter by projectId, unreceivedOnly |
| `GET /api/v1/cash/receivables/{id}` | `cash.receivable.view` | |
| `POST /api/v1/cash/receivables` | `cash.receivable.create` | Manual entry |
| `PATCH /api/v1/cash/receivables/{id}/mark-received` | `cash.receivable.update` | |
| `GET /api/v1/cash/payables` | `cash.payable.view` | Filter by projectId, unpaidOnly |
| `GET /api/v1/cash/payables/{id}` | `cash.payable.view` | |
| `PATCH /api/v1/cash/payables/{id}/mark-paid` | `cash.payable.update` | |

---

## 6. Evidence

```
dotnet build backend/Construction.sln -warnaserror  → Build succeeded. 0 errors.
dotnet test backend/tests/Modules/Cash/Cash.Domain.Tests
  → Passed! Failed: 0, Passed: 20, Skipped: 0, Total: 20
Integration tests: require INTEGRATION_TESTS_ENABLED=true + live PostgreSQL 18
  → 4 tests: migration, RLS, unique-source, MarkReceived via EF Core
```

---

## 7. Decisions

| Id | Decision |
|---|---|
| D-CSH-201-1 | Priority 1-5 is auto-calculated from DueDate at creation time; can be overridden manually. |
| D-CSH-201-2 | Confidence (high/medium/low) mirrors Notion Spec 10 enum, stored alongside probability_pct. |
| D-CSH-201-3 | `PaymentCertificateIssuedConsumer` deferred — CON-105 event not yet on main (Contracts module pending). |
| D-CSH-201-4 | Api layer references Infrastructure directly (matches CostModule pattern) for DbContext queries. |

---

## 8. Gaps

| Id | Gap | Impact |
|---|---|---|
| G-CSH-201-1 | `PaymentCertificateIssuedConsumer` (CON-105) not implemented | Receivables from Contracts module not auto-created; can be entered manually |
| G-CSH-201-2 | Payable tests `PayablePostgresTests.cs` deferred to follow-up commit | Integration test coverage partial |
