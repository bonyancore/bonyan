# CSH-202 — Workflow Additions & Missing Integrations

**Ticket:** CSH-202 (13-Week Cash Flow Forecast)  
**Status:** DONE (with gaps)  
**Last Updated:** 2026-12-21  

---

## 1. Missing Integration: Bank Balance Opening

**Gap:**
```markdown
G-CSH-202-1: Opening balance hardcoded to 0; no bank balance integration yet
  → Forecast starts from 0 instead of actual bank balance
```

**Required Implementation:**

### **1.1 Bank Account Balance Entity**

```csharp
// Cash.Core/Domain/BankAccount.cs
public sealed class BankAccount : Entity
{
    public Guid TenantId { get; private set; }
    public Guid ProjectId { get; private set; }
    public string BankName { get; private set; }
    public string AccountNumber { get; private set; }
    public string Currency { get; private set; }
    public decimal CurrentBalance { get; private set; }
    public DateOnly BalanceDate { get; private set; }
    public Guid UpdatedBy { get; private set; }

    public static BankAccount Create(
        Guid tenantId,
        Guid projectId,
        string bankName,
        string accountNumber,
        string currency,
        decimal openingBalance,
        DateOnly balanceDate,
        Guid createdBy,
        IClock clock)
    {
        return new BankAccount
        {
            Id = Guid.NewGuid(),
            TenantId = tenantId,
            ProjectId = projectId,
            BankName = bankName,
            AccountNumber = accountNumber,
            Currency = currency,
            CurrentBalance = openingBalance,
            BalanceDate = balanceDate,
            CreatedBy = createdBy,
            CreatedAt = clock.UtcNow
        };
    }

    public void UpdateBalance(decimal newBalance, DateOnly balanceDate, Guid updatedBy, IClock clock)
    {
        if (balanceDate < BalanceDate)
            throw DomainRuleViolation.Create("cash.balance_date_regression", 
                "Cannot update with older balance date");

        CurrentBalance = newBalance;
        BalanceDate = balanceDate;
        UpdatedBy = updatedBy;
        UpdatedAt = clock.UtcNow;
        RowVersion++;
    }
}
```

### **1.2 Database Migration**

```csharp
// Cash.Infrastructure/Persistence/Migrations/20261221120000_AddBankAccounts.cs
protected override void Up(MigrationBuilder migrationBuilder)
{
    migrationBuilder.Sql("""
        CREATE TABLE cash.bank_accounts (
            id uuid PRIMARY KEY,
            tenant_id uuid NOT NULL,
            project_id uuid NOT NULL,
            bank_name text NOT NULL,
            account_number text NOT NULL,
            currency text NOT NULL CHECK (LENGTH(currency) = 3),
            current_balance numeric(18,4) NOT NULL,
            balance_date date NOT NULL,
            created_by uuid NOT NULL,
            updated_by uuid,
            created_at timestamptz NOT NULL DEFAULT now(),
            updated_at timestamptz,
            row_version int NOT NULL DEFAULT 1,
            CONSTRAINT uq_bank_accounts_tenant_project_account 
                UNIQUE (tenant_id, project_id, account_number)
        );

        CREATE INDEX ix_bank_accounts_project 
            ON cash.bank_accounts (tenant_id, project_id);
    """);

    migrationBuilder.EnableTenantRowLevelSecurity("cash", "bank_accounts");
}
```

### **1.3 Update Forecast Service**

```csharp
// Cash.Infrastructure/Application/CashForecastService.cs
public async Task<CashForecastView> GetForecastAsync(
    Guid tenantId,
    Guid projectId,
    DateOnly startWeek,
    int weeks,
    decimal floorAmount,
    CancellationToken cancellationToken)
{
    // NEW: Get actual bank balance
    var bankAccount = await _dbContext.BankAccounts
        .Where(b => b.TenantId == tenantId && b.ProjectId == projectId)
        .OrderByDescending(b => b.BalanceDate)
        .FirstOrDefaultAsync(cancellationToken);

    var openingBalance = bankAccount?.CurrentBalance ?? 0m;
    var balanceDate = bankAccount?.BalanceDate ?? startWeek;

    // If balance is older than forecast start, warn
    if (balanceDate < startWeek)
    {
        // Log warning: stale bank balance
    }

    // ... rest of forecast calculation using openingBalance
}
```

### **1.4 REST API Endpoints**

```csharp
// Cash.Api/CashApiRegistration.cs
app.MapGet("/api/v1/cash/bank-accounts/{projectId}", async (
    Guid projectId,
    CashDbContext dbContext,
    CancellationToken ct) =>
{
    var accounts = await dbContext.BankAccounts
        .Where(b => b.ProjectId == projectId)
        .OrderBy(b => b.BankName)
        .ToListAsync(ct);

    return Results.Ok(accounts);
})
.RequireAuthorization()
.RequirePermission("cash.bank_account.view");

app.MapPost("/api/v1/cash/bank-accounts", async (
    CreateBankAccountRequest request,
    CashDbContext dbContext,
    IClock clock,
    CancellationToken ct) =>
{
    var account = BankAccount.Create(
        request.TenantId,
        request.ProjectId,
        request.BankName,
        request.AccountNumber,
        request.Currency,
        request.OpeningBalance,
        request.BalanceDate,
        request.CreatedBy,
        clock);

    dbContext.BankAccounts.Add(account);
    await dbContext.SaveChangesAsync(ct);

    return Results.Created($"/api/v1/cash/bank-accounts/{account.Id}", account);
})
.RequireAuthorization()
.RequirePermission("cash.bank_account.create");

app.MapPatch("/api/v1/cash/bank-accounts/{id}/update-balance", async (
    Guid id,
    UpdateBalanceRequest request,
    CashDbContext dbContext,
    IClock clock,
    CancellationToken ct) =>
{
    var account = await dbContext.BankAccounts.FindAsync(new object[] { id }, ct);
    if (account is null)
        return Results.NotFound();

    account.UpdateBalance(request.NewBalance, request.BalanceDate, request.UpdatedBy, clock);
    await dbContext.SaveChangesAsync(ct);

    return Results.Ok(account);
})
.RequireAuthorization()
.RequirePermission("cash.bank_account.update");
```

---

## 2. Missing Workflow: Bank Statement Import

**Purpose:** Auto-update bank balance from imported bank statements.

### **2.1 Event Consumer**

```csharp
// Cash.Infrastructure/Integration/Inbound/BankStatementImportedConsumer.cs
public sealed class BankStatementImportedConsumer(
    IServiceScopeFactory scopeFactory,
    IProcessedEventStore eventStore,
    ITenantSetter tenantSetter,
    IClock clock)
    : IdempotentConsumer<BankStatementImportedV1>(eventStore, tenantSetter)
{
    public override string ModuleCode => "cash";

    protected override async Task HandleInTransactionAsync(
        EventEnvelope<BankStatementImportedV1> envelope,
        IConsumerTransactionContext context,
        CancellationToken cancellationToken)
    {
        var evt = envelope.Payload;

        await using var scope = scopeFactory.CreateAsyncScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<CashDbContext>();

        var account = await dbContext.BankAccounts
            .FirstOrDefaultAsync(b => 
                b.TenantId == envelope.TenantId && 
                b.AccountNumber == evt.AccountNumber,
                cancellationToken);

        if (account is null)
        {
            // Create new account from first statement
            account = BankAccount.Create(
                envelope.TenantId,
                evt.ProjectId,
                evt.BankName,
                evt.AccountNumber,
                evt.Currency,
                evt.ClosingBalance,
                DateOnly.FromDateTime(evt.StatementDate),
                Guid.Empty,
                clock);

            dbContext.BankAccounts.Add(account);
        }
        else
        {
            // Update existing account balance
            account.UpdateBalance(
                evt.ClosingBalance,
                DateOnly.FromDateTime(evt.StatementDate),
                Guid.Empty,
                clock);
        }

        await dbContext.SaveChangesAsync(cancellationToken);
    }
}
```

**Event Contract:**
```csharp
// finance.bank_statement.imported.v1
{
  "statementId": "uuid",
  "projectId": "uuid",
  "bankName": "string",
  "accountNumber": "string",
  "currency": "string",
  "statementDate": "datetime",
  "openingBalance": "decimal",
  "closingBalance": "decimal",
  "transactions": []
}
```

---

## 3. Missing Workflow: Monte Carlo Simulation

**Gap:**
```markdown
G-CSH-202-2: Monte Carlo simulation for shortfall probability not implemented
  → Heuristic (20%/80%) used instead
```

**Required Implementation:**

### **3.1 Monte Carlo Service**

```csharp
// Cash.Core/Application/Ports/IMonteCarloSimulationService.cs
public interface IMonteCarloSimulationService
{
    Task<ShortfallProbability> SimulateShortfallAsync(
        Guid tenantId,
        Guid projectId,
        DateOnly weekStart,
        decimal openingBalance,
        decimal floorAmount,
        int iterations = 10000,
        CancellationToken cancellationToken = default);
}

// Cash.Infrastructure/Application/MonteCarloSimulationService.cs
public sealed class MonteCarloSimulationService : IMonteCarloSimulationService
{
    public async Task<ShortfallProbability> SimulateShortfallAsync(...)
    {
        var receivables = await GetReceivablesForWeek(weekStart);
        var payables = await GetPayablesForWeek(weekStart);

        int shortfallCount = 0;

        for (int i = 0; i < iterations; i++)
        {
            var simulatedInflows = SimulateInflows(receivables);
            var simulatedOutflows = SimulateOutflows(payables);
            var closing = openingBalance + simulatedInflows - simulatedOutflows;

            if (closing < floorAmount)
                shortfallCount++;
        }

        return new ShortfallProbability
        {
            Probability = (decimal)shortfallCount / iterations,
            Confidence = CalculateConfidence(iterations)
        };
    }

    private decimal SimulateInflows(IEnumerable<Receivable> receivables)
    {
        decimal total = 0;
        foreach (var r in receivables)
        {
            // Sample from distribution based on probability
            var random = Random.Shared.NextDouble();
            if (random <= r.ProbabilityPct / 100.0)
                total += r.AmountBase;
        }
        return total;
    }

    private decimal SimulateOutflows(IEnumerable<Payable> payables)
    {
        // Payables are certain obligations
        return payables.Sum(p => p.AmountBase);
    }
}
```

### **3.2 Update Forecast Calculation**

```csharp
// Use Monte Carlo if available, fallback to heuristic
var shortfallProb = _monteCarloService != null
    ? await _monteCarloService.SimulateShortfallAsync(...)
    : CalculateHeuristicProbability(closing, floorAmount, nearTermInflows);
```

---

## 4. Missing Workflow: Forecast Alerts

**Purpose:** Notify stakeholders when shortfall detected.

### **4.1 Shortfall Detection Job**

```csharp
// Cash.Infrastructure/Jobs/CashForecastMonitorJob.cs
public sealed class CashForecastMonitorJob : IJob
{
    public string Code => "cash.forecast_monitor";

    public async Task ExecuteAsync(JobContext context, CancellationToken cancellationToken)
    {
        var forecast = await _forecastService.GetForecastAsync(
            context.TenantId,
            context.ProjectId,
            DateOnly.FromDateTime(DateTime.UtcNow),
            weeks: 4, // Monitor next 4 weeks
            floorAmount: 0,
            cancellationToken);

        if (forecast.DeficitWeeks > 0)
        {
            // Send notification to project manager + CFO
            await _notificationService.SendAsync(new NotificationIntent
            {
                TemplateCode = "cash.forecast_shortfall",
                TenantId = context.TenantId,
                Recipients = await ResolveRecipients(context.ProjectId),
                Data = new
                {
                    ProjectName = context.ProjectName,
                    DeficitWeeks = forecast.DeficitWeeks,
                    LowestBalance = forecast.LowestBalance,
                    ForecastLink = $"/projects/{context.ProjectId}/cash/forecast"
                }
            });
        }
    }

    private async Task<List<Guid>> ResolveRecipients(Guid projectId)
    {
        // Get project manager
        var pm = await _projectService.GetProjectManagerAsync(projectId);
        
        // Get users with cash.forecast.view permission
        var viewers = await _identityService.GetUsersWithPermissionAsync("cash.forecast.view");

        return new List<Guid> { pm.UserId }.Concat(viewers.Select(v => v.Id)).ToList();
    }
}
```

### **4.2 Job Schedule**

```csharp
// Register daily at 8 AM
services.AddJob<CashForecastMonitorJob>(
    schedule: "0 8 * * *", // Daily at 8 AM
    queue: "default",
    enabledByDefault: true);
```

---

## 5. Acceptance Criteria

### Bank Balance Integration:
- [ ] `cash.bank_accounts` table created
- [ ] RLS enforced on bank_accounts
- [ ] Opening balance from most recent bank account
- [ ] Warning logged if balance is stale (>7 days old)
- [ ] API endpoints for bank account CRUD
- [ ] Integration tests pass

### Bank Statement Import:
- [ ] `BankStatementImportedConsumer` implemented
- [ ] Event contract confirmed with Finance module
- [ ] Auto-creates account if not exists
- [ ] Updates existing account balance
- [ ] Idempotent via processed_events

### Monte Carlo Simulation:
- [ ] `IMonteCarloSimulationService` interface defined
- [ ] 10,000 iterations default
- [ ] Probability distribution per receivable
- [ ] Performance <2 seconds for 13-week forecast
- [ ] Unit tests with known distributions

### Forecast Alerts:
- [ ] `CashForecastMonitorJob` registered
- [ ] Runs daily at 8 AM per tenant
- [ ] Notification sent when deficit detected
- [ ] Recipients include PM + users with cash.forecast.view
- [ ] Alert contains deficit weeks + lowest balance

---

## 6. Dependencies

| Feature | Depends On | Status |
|---|---|---|
| Bank Balance Integration | Cash module only | ✅ Ready |
| Bank Statement Import | FIN-401 event contract | ⏳ Finance module pending |
| Monte Carlo Simulation | Cash module only | ✅ Ready (compute-only) |
| Forecast Alerts | PLT-209 Notification System | ⏳ PLT-209 pending |

---

## 7. Implementation Priority

1. **Priority 1 (High):** Bank Balance Integration  
   → Required for accurate forecasts

2. **Priority 2 (Medium):** Forecast Alerts  
   → Proactive shortfall detection

3. **Priority 3 (Low):** Bank Statement Import  
   → Automation convenience (manual entry works)

4. **Priority 4 (Nice-to-Have):** Monte Carlo Simulation  
   → Heuristic is acceptable for MVP

---

**Next Action:**  
1. Implement bank_accounts table + API  
2. Update forecast service to use actual opening balance  
3. Coordinate with Finance module for bank statement event contract
