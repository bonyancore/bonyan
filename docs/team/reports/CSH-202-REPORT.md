# CSH-202 — 13-Week Cash Flow Forecast

**Branch:** `feat/csh-202-cash-forecast` · **Base:** `feat/csh-201-receivables-payables`  
**Status: DONE**

---

## 1. What was built (Spec 10 §3)

| File | What |
|---|---|
| `Cash.Contracts/Dtos/CashForecastDto.cs` | `CashForecastView`, `WeeklyCashPosition`, `ConsolidatedForecastView` |
| `Cash.Core/Application/Ports/ICashForecastService.cs` | Service interface |
| `Cash.Infrastructure/Application/CashForecastService.cs` | 13-week rolling forecast implementation |
| `Cash.Api/CashApiRegistration.cs` (updated) | 2 new endpoints: `/forecast` + `/forecast/consolidated` |
| `Cash.Domain.Tests/CashForecastCalculationTests.cs` | 17 domain-level proof tests |

---

## 2. Algorithm (Spec 10 §3)

```
For each week w in [0, weeks):
    weekStart = startWeek + w*7
    weekEnd   = startWeek + (w+1)*7 - 1

    inflows  = SUM(receivable.amount × probability_pct / 100)  -- probability-weighted
                WHERE expectedDate IN [weekStart, weekEnd] AND NOT received

    outflows = SUM(payable.amount)                              -- full obligation
                WHERE dueDate IN [weekStart, weekEnd] AND NOT paid

    closing = opening + inflows - outflows

    isShortfall = closing < floorAmount    -- Spec 10: even if positive
    shortfallProbability = ...             -- heuristic (see §3 below)

    opening(w+1) = closing(w)
```

**Shortfall probability heuristic:**
- `closing < floorAmount AND near-term high-prob inflows (≥70%, next 14 days) ≥ shortfall` → 0.2 (low risk)
- Otherwise → 0.8 (high risk)

---

## 3. REST API

| Endpoint | Permission | Notes |
|---|---|---|
| `GET /api/v1/cash/forecast?projectId={id}&weeks=13&floorAmount=0` | `cash.forecast.view` | Single project |
| `GET /api/v1/cash/forecast/consolidated?projectIds[]=A&projectIds[]=B` | `cash.forecast.view` | Multi-project |

Both accept `startWeek` (defaults to current Sunday) and `weeks` (1–52).

---

## 4. Response shape

```json
{
  "projectId": "...",
  "startWeek": "2026-12-07",
  "weeks": 13,
  "positions": [
    {
      "weekNumber": 1,
      "weekStarting": "2026-12-07",
      "openingBalance": 0,
      "expectedInflows": 85000,
      "expectedOutflows": 50000,
      "closingBalance": 35000,
      "shortfallProbability": 0.0,
      "isShortfall": false
    }
  ],
  "lowestBalance": -20000,
  "deficitWeeks": 1,
  "generatedAt": "2026-12-10"
}
```

---

## 5. Evidence

```
dotnet build backend/src/Modules/Cash/Cash.Module/Cash.Module.csproj -warnaserror
  → Build succeeded. 0 errors.

dotnet test backend/tests/Modules/Cash/Cash.Domain.Tests
  → Passed! Failed: 0, Passed: 37, Skipped: 0, Total: 37
    (20 from CSH-201 + 17 new from CSH-202)
```

---

## 6. Decisions

| Id | Decision |
|---|---|
| D-CSH-202-1 | Week starts on Sunday (aligns with ISO week convention in the region). |
| D-CSH-202-2 | Inflows are probability-weighted (expected value); outflows are full (obligations are certain). |
| D-CSH-202-3 | `floorAmount = 0` by default; Spec 10 defines shortfall as `closing < floor`, not just `< 0`. |
| D-CSH-202-4 | Shortfall probability uses simplified heuristic; Monte Carlo deferred to v2. |
| D-CSH-202-5 | Opening balance = 0 (first week); a future ticket will read actual bank balance from Core. |

---

## 7. Gaps

| Id | Gap | Impact |
|---|---|---|
| G-CSH-202-1 | Opening balance hardcoded to 0; no bank balance integration yet | Forecast starts from 0 |
| G-CSH-202-2 | Monte Carlo simulation for shortfall probability not implemented | Heuristic (20%/80%) used |
| G-CSH-202-3 | Integration tests for forecast service deferred | Requires INTEGRATION_TESTS_ENABLED |
