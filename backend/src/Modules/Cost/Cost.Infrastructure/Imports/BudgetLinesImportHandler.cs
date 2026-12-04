using System.Data.Common;
using Construction.Cost.Core.Domain.Budgets;
using Construction.Cost.Infrastructure.Persistence;
using Construction.Kernel.Tenancy;
using Construction.Platform.Contracts;
using Construction.Platform.Core.Application.Imports;
using Microsoft.EntityFrameworkCore;

namespace Construction.Cost.Infrastructure.Imports;

/// <summary>
/// The first real import type of PLT-210 (plan §5.4, W01–W04): budget lines into an existing draft.
/// Platform owns the pipeline and the transaction; this handler owns the Cost rules and writes only
/// through the Cost aggregate — Platform never touches <c>cost.*</c> tables.
/// </summary>
public sealed class BudgetLinesImportHandler(CostDbContext db, ITenantContext tenantContext)
    : IImportTypeHandler
{
    public const string BudgetIdOption = "budgetId";

    private static readonly ImportColumn[] ColumnSet =
    [
        new("workPackageId", "حزمة الأعمال", "Work package", ImportColumnType.Identifier, Required: true,
            Aliases: ["workPackage", "حزمة العمل"], Example: "0f8fad5b-d9cb-469f-a165-70867728950e"),
        new("costCodeId", "كود التكلفة", "Cost code", ImportColumnType.Identifier, Required: true,
            Aliases: ["costCode", "كود البند"], Example: "7c9e6679-7425-40de-944b-e07fc1f90ae7"),
        new("material", "مواد", "Material", ImportColumnType.Number, Example: "1200.50"),
        new("labour", "عمالة", "Labour", ImportColumnType.Number),
        new("subcontract", "مقاول باطن", "Subcontract", ImportColumnType.Number),
        new("equipment", "معدات", "Equipment", ImportColumnType.Number),
        new("other", "أخرى", "Other", ImportColumnType.Number),
        new("budgetQty", "الكمية", "Quantity", ImportColumnType.Number),
        new("budgetUnitRate", "سعر الوحدة", "Unit rate", ImportColumnType.Number),
        new("unitCode", "وحدة القياس", "Unit", ImportColumnType.Text)
    ];

    public string Code => "cost.budget_lines";

    public string OwnerModule => "cost";

    public string PermissionCode => "cost.budget.import";

    public string NameAr => "بنود الموازنة";

    public string NameEn => "Budget lines";

    public IReadOnlyList<ImportColumn> Columns => ColumnSet;

    public bool SupportsSkipErrors => true;

    public int MaxRows => 5_000;

    public bool RequiresSecondVerification => false;

    public async Task<ImportValidationResult> ValidateAsync(
        IReadOnlyList<ImportRowInput> rows,
        ImportContext context,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(rows);
        ArgumentNullException.ThrowIfNull(context);

        var issues = new List<ImportValidationIssue>();

        if (!TryGetBudgetId(context, out var budgetId))
        {
            issues.Add(new ImportValidationIssue(
                rows.Count > 0 ? rows[0].RowNo : 1, null, "cost.budget_id_required"));
            return new ImportValidationResult(issues);
        }

        var budget = await db.Budgets
            .AsNoTracking()
            .Include(candidate => candidate.Lines)
            .FirstOrDefaultAsync(candidate => candidate.Id == budgetId, cancellationToken)
            .ConfigureAwait(false);

        if (budget is null)
        {
            issues.Add(new ImportValidationIssue(
                rows.Count > 0 ? rows[0].RowNo : 1, null, "cost.budget_not_found"));
            return new ImportValidationResult(issues);
        }

        if (budget.Status != BudgetStatus.Draft)
        {
            foreach (var row in rows)
            {
                issues.Add(new ImportValidationIssue(row.RowNo, null, "cost.budget_not_editable"));
            }

            return new ImportValidationResult(issues);
        }

        var existing = budget.Lines
            .Select(line => (line.WorkPackageId, line.CostCodeId))
            .ToHashSet();
        var seen = new HashSet<(Guid, Guid)>();

        foreach (var row in rows)
        {
            if (!TryGetId(row, "workPackageId", out var workPackageId)
                || !TryGetId(row, "costCodeId", out var costCodeId))
            {
                continue;
            }

            var pair = (workPackageId, costCodeId);
            if (existing.Contains(pair) || !seen.Add(pair))
            {
                issues.Add(new ImportValidationIssue(row.RowNo, null, "cost.line_duplicate"));
            }
        }

        return new ImportValidationResult(issues);
    }

    public async Task<IReadOnlyList<Guid>> CommitChunkAsync(
        IReadOnlyList<ImportRowInput> rows,
        ImportContext context,
        DbConnection connection,
        DbTransaction transaction,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(rows);
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(connection);
        ArgumentNullException.ThrowIfNull(transaction);

        if (!TryGetBudgetId(context, out var budgetId))
        {
            throw new BudgetImportException("cost.budget_id_required");
        }

        await using var costDb = new CostDbContext(
            new DbContextOptionsBuilder<CostDbContext>()
                .UseNpgsql(connection)
                .UseSnakeCaseNamingConvention()
                .Options,
            tenantContext);

        await costDb.Database.UseTransactionAsync(transaction, cancellationToken).ConfigureAwait(false);

        var budget = await costDb.Budgets
            .Include(candidate => candidate.Lines)
            .FirstOrDefaultAsync(candidate => candidate.Id == budgetId, cancellationToken)
            .ConfigureAwait(false);

        if (budget is null)
        {
            throw new BudgetImportException("cost.budget_not_found");
        }

        if (budget.Status != BudgetStatus.Draft)
        {
            throw new BudgetImportException("cost.budget_not_editable");
        }

        var created = new List<CostBudgetLine>(rows.Count);
        var ids = new List<Guid>(rows.Count);

        foreach (var row in rows)
        {
            var id = Guid.CreateVersion7();
            var line = CostBudgetLine.Create(
                id,
                context.TenantId,
                budget.Id,
                GetId(row, "workPackageId"),
                GetId(row, "costCodeId"),
                GetDecimal(row, "material"),
                GetDecimal(row, "labour"),
                GetDecimal(row, "subcontract"),
                GetDecimal(row, "equipment"),
                GetDecimal(row, "other"),
                GetNullableDecimal(row, "budgetQty"),
                GetNullableDecimal(row, "budgetUnitRate"),
                GetText(row, "unitCode"));

            created.Add(line);
            ids.Add(id);
        }

        // Every imported line stays unverified (W04): submit refuses it until Core confirms the refs.
        budget.ReplaceLines(budget.Lines.Concat(created));
        await costDb.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        return ids;
    }

    private static bool TryGetBudgetId(ImportContext context, out Guid budgetId)
    {
        budgetId = Guid.Empty;
        return context.Options is not null
            && context.Options.TryGetValue(BudgetIdOption, out var raw)
            && Guid.TryParse(raw, out budgetId)
            && budgetId != Guid.Empty;
    }

    private static bool TryGetId(ImportRowInput row, string key, out Guid id)
    {
        id = Guid.Empty;
        return row.Parsed.TryGetValue(key, out var value) && TryAsGuid(value, out id);
    }

    private static Guid GetId(ImportRowInput row, string key) =>
        row.Parsed.TryGetValue(key, out var value) && TryAsGuid(value, out var id)
            ? id
            : Guid.Empty;

    private static bool TryAsGuid(object? value, out Guid id)
    {
        id = value switch
        {
            Guid guid => guid,
            string text when Guid.TryParse(text, out var parsed) => parsed,
            _ => Guid.Empty
        };

        return id != Guid.Empty;
    }

    private static decimal GetDecimal(ImportRowInput row, string key) => row.Parsed.TryGetValue(key, out var value)
        ? value switch
        {
            decimal number => number,
            double number => (decimal)number,
            int number => number,
            long number => number,
            string text when decimal.TryParse(text, out var parsed) => parsed,
            _ => 0m
        }
        : 0m;

    private static decimal? GetNullableDecimal(ImportRowInput row, string key) =>
        row.Parsed.ContainsKey(key) ? GetDecimal(row, key) : null;

    private static string? GetText(ImportRowInput row, string key) => row.Parsed.TryGetValue(key, out var value)
        ? value as string ?? value?.ToString()
        : null;
}
