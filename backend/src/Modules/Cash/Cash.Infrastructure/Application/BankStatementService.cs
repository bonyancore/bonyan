using System.Globalization;
using System.Text;
using Construction.Cash.Contracts;
using Construction.Cash.Contracts.Dtos;
using Construction.Cash.Core.Application.Ports;
using Construction.Cash.Core.Domain;
using Construction.Cash.Infrastructure.Persistence;
using Construction.Kernel;
using Microsoft.EntityFrameworkCore;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace Construction.Cash.Infrastructure.Application;

/// <summary>CSH-212 bank statement import, auto/manual matching, reconciliation and export.</summary>
public sealed class BankStatementService(
    CashDbContext db,
    TimeProvider? timeProvider = null) : IBankStatementService
{
    private static readonly object PdfLicenseLock = new();
    private static readonly string[] PdfLineHeaders = ["#", "Date", "Description", "Reference", "Amount"];
    private static bool _pdfLicenseConfigured;
    private static readonly int AutoMatchDayTolerance = 3;

    private readonly TimeProvider _clock = timeProvider ?? TimeProvider.System;

    public async Task<Result<BankStatementDto>> ImportAsync(
        Guid tenantId,
        ImportBankStatementRequest request,
        Guid actorId,
        CancellationToken cancellationToken = default)
    {
        var account = await db.BankAccounts
            .FirstOrDefaultAsync(
                x => x.TenantId == tenantId && x.Id == request.BankAccountId,
                cancellationToken)
            .ConfigureAwait(false);
        if (account is null)
        {
            return Failure(Error.NotFound(
                CashErrorCodes.BankAccountNotFound,
                CashErrorCodes.English(CashErrorCodes.BankAccountNotFound)));
        }

        var parsed = BankStatementCsvParser.Parse(request.CsvContent);
        if (parsed.IsFailure)
        {
            return Failure(parsed.Error);
        }

        var now = _clock.GetUtcNow();
        var net = parsed.Value.Sum(x => x.Amount);
        var statement = BankStatement.Create(
            tenantId,
            account.Id,
            account.Currency,
            request.StatementDate,
            request.OpeningBalance,
            request.ClosingBalance,
            net,
            parsed.Value.Count,
            actorId,
            now,
            request.StatementReference,
            request.FileName);

        var lines = parsed.Value
            .Select(x => BankStatementLine.Create(
                tenantId, statement.Id, x.LineNumber, x.TransactionDate,
                x.Description, x.Reference, x.Amount))
            .ToList();

        db.BankStatements.Add(statement);
        db.BankStatementLines.AddRange(lines);
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        await TryAutoMatchAsync(tenantId, statement, lines, actorId, now, cancellationToken).ConfigureAwait(false);
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return Result.Success(ToDto(statement, lines));
    }

    public async Task<Result<BankStatementDto>> AutoMatchAsync(
        Guid tenantId,
        Guid statementId,
        Guid actorId,
        CancellationToken cancellationToken = default)
    {
        var statement = await db.BankStatements
            .FirstOrDefaultAsync(x => x.TenantId == tenantId && x.Id == statementId, cancellationToken)
            .ConfigureAwait(false);
        if (statement is null)
        {
            return Failure(Error.NotFound(
                CashErrorCodes.BankStatementNotFound,
                CashErrorCodes.English(CashErrorCodes.BankStatementNotFound)));
        }

        var lines = await LoadLinesAsync(tenantId, statement.Id, cancellationToken).ConfigureAwait(false);
        await TryAutoMatchAsync(
                tenantId, statement, lines, actorId, _clock.GetUtcNow(), cancellationToken)
            .ConfigureAwait(false);
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return Result.Success(ToDto(statement, lines));
    }

    public async Task<Result<BankStatementDto>> ManualMatchAsync(
        Guid tenantId,
        Guid statementId,
        Guid lineId,
        ManualMatchBankStatementLineRequest request,
        Guid actorId,
        CancellationToken cancellationToken = default)
    {
        var statement = await db.BankStatements
            .FirstOrDefaultAsync(x => x.TenantId == tenantId && x.Id == statementId, cancellationToken)
            .ConfigureAwait(false);
        if (statement is null)
        {
            return Failure(Error.NotFound(
                CashErrorCodes.BankStatementNotFound,
                CashErrorCodes.English(CashErrorCodes.BankStatementNotFound)));
        }

        var line = await db.BankStatementLines
            .FirstOrDefaultAsync(
                x => x.TenantId == tenantId && x.StatementId == statementId && x.Id == lineId,
                cancellationToken)
            .ConfigureAwait(false);
        if (line is null)
        {
            return Failure(Error.NotFound(
                CashErrorCodes.BankStatementLineNotFound,
                CashErrorCodes.English(CashErrorCodes.BankStatementLineNotFound)));
        }

        if ((request.PayableId.HasValue ? 1 : 0) + (request.ReceivableId.HasValue ? 1 : 0) != 1)
        {
            return Failure(Error.Validation(
                CashErrorCodes.BankStatementInvalidMatch,
                CashErrorCodes.English(CashErrorCodes.BankStatementInvalidMatch)));
        }

        if (line.IsMatched)
        {
            return Failure(Error.Conflict(
                CashErrorCodes.BankStatementLineAlreadyMatched,
                CashErrorCodes.English(CashErrorCodes.BankStatementLineAlreadyMatched)));
        }

        if (request.PayableId is { } payableId)
        {
            var payable = await db.Payables
                .FirstOrDefaultAsync(x => x.TenantId == tenantId && x.Id == payableId, cancellationToken)
                .ConfigureAwait(false);
            if (payable is null)
            {
                return Failure(Error.NotFound(
                    CashErrorCodes.BankStatementTargetNotFound,
                    CashErrorCodes.English(CashErrorCodes.BankStatementTargetNotFound)));
            }

            if (!payable.Paid || payable.PaidDate is null ||
                payable.PaidAmountBase != -line.Amount ||
                !string.Equals(payable.Currency, statement.Currency, StringComparison.OrdinalIgnoreCase) ||
                line.Amount >= 0m)
            {
                return Failure(Error.Validation(
                    CashErrorCodes.BankStatementTargetNotEligible,
                    CashErrorCodes.English(CashErrorCodes.BankStatementTargetNotEligible)));
            }

            var alreadyMatched = await db.BankStatementLines.AnyAsync(
                x => x.TenantId == tenantId && x.Id != line.Id && x.MatchedPayableId == payableId,
                cancellationToken).ConfigureAwait(false);
            if (alreadyMatched)
            {
                return Failure(Error.Conflict(
                    CashErrorCodes.BankStatementTargetAlreadyMatched,
                    CashErrorCodes.English(CashErrorCodes.BankStatementTargetAlreadyMatched)));
            }
        }
        else if (request.ReceivableId is { } receivableId)
        {
            var receivable = await db.Receivables
                .FirstOrDefaultAsync(x => x.TenantId == tenantId && x.Id == receivableId, cancellationToken)
                .ConfigureAwait(false);
            if (receivable is null)
            {
                return Failure(Error.NotFound(
                    CashErrorCodes.BankStatementTargetNotFound,
                    CashErrorCodes.English(CashErrorCodes.BankStatementTargetNotFound)));
            }

            if (!receivable.Received ||
                receivable.ReceivedAmountBase != line.Amount ||
                !string.Equals(receivable.Currency, statement.Currency, StringComparison.OrdinalIgnoreCase) ||
                line.Amount <= 0m)
            {
                return Failure(Error.Validation(
                    CashErrorCodes.BankStatementTargetNotEligible,
                    CashErrorCodes.English(CashErrorCodes.BankStatementTargetNotEligible)));
            }

            var alreadyMatched = await db.BankStatementLines.AnyAsync(
                x => x.TenantId == tenantId && x.Id != line.Id && x.MatchedReceivableId == receivableId,
                cancellationToken).ConfigureAwait(false);
            if (alreadyMatched)
            {
                return Failure(Error.Conflict(
                    CashErrorCodes.BankStatementTargetAlreadyMatched,
                    CashErrorCodes.English(CashErrorCodes.BankStatementTargetAlreadyMatched)));
            }
        }

        try
        {
            line.ManualMatch(request.PayableId, request.ReceivableId, actorId, _clock.GetUtcNow());
        }
        catch (DomainRuleViolation ex)
        {
            return Failure(Error.Conflict(ex.Code, ex.Message));
        }

        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        var allLines = await LoadLinesAsync(tenantId, statement.Id, cancellationToken).ConfigureAwait(false);
        return Result.Success(ToDto(statement, allLines));
    }

    public async Task<BankStatementDto?> GetAsync(
        Guid tenantId,
        Guid statementId,
        CancellationToken cancellationToken = default)
    {
        var statement = await db.BankStatements
            .AsNoTracking()
            .FirstOrDefaultAsync(x => x.TenantId == tenantId && x.Id == statementId, cancellationToken)
            .ConfigureAwait(false);
        if (statement is null)
        {
            return null;
        }

        var lines = await db.BankStatementLines
            .AsNoTracking()
            .Where(x => x.TenantId == tenantId && x.StatementId == statementId)
            .OrderBy(x => x.LineNumber).ThenBy(x => x.Id)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        return ToDto(statement, lines);
    }

    public async Task<IReadOnlyList<BankStatementDto>> ListAsync(
        Guid tenantId,
        Guid? bankAccountId,
        CancellationToken cancellationToken = default)
    {
        var query = db.BankStatements.AsNoTracking().Where(x => x.TenantId == tenantId);
        if (bankAccountId.HasValue)
        {
            query = query.Where(x => x.BankAccountId == bankAccountId.Value);
        }

        var statements = await query
            .OrderByDescending(x => x.StatementDate).ThenByDescending(x => x.ImportedAt)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        if (statements.Count == 0)
        {
            return [];
        }

        var ids = statements.Select(x => x.Id).ToArray();
        var lines = await db.BankStatementLines
            .AsNoTracking()
            .Where(x => x.TenantId == tenantId && ids.Contains(x.StatementId))
            .OrderBy(x => x.LineNumber).ThenBy(x => x.Id)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        var lookup = lines.GroupBy(x => x.StatementId).ToDictionary(g => g.Key, g => g.ToList());
        return statements
            .Select(statement => ToDto(
                statement,
                lookup.TryGetValue(statement.Id, out var statementLines) ? statementLines : []))
            .ToList();
    }

    public async Task<Result<BankStatementExportFile>> ExportAsync(
        Guid tenantId,
        Guid statementId,
        string? format,
        CancellationToken cancellationToken = default)
    {
        var normalized = string.IsNullOrWhiteSpace(format) ? "csv" : format.Trim().ToLowerInvariant();
        if (normalized is not ("csv" or "pdf"))
        {
            return Result.Failure<BankStatementExportFile>(Error.Validation(
                CashErrorCodes.BankStatementInvalidExportFormat,
                CashErrorCodes.English(CashErrorCodes.BankStatementInvalidExportFormat)));
        }

        var statement = await GetAsync(tenantId, statementId, cancellationToken).ConfigureAwait(false);
        if (statement is null)
        {
            return Result.Failure<BankStatementExportFile>(Error.NotFound(
                CashErrorCodes.BankStatementNotFound,
                CashErrorCodes.English(CashErrorCodes.BankStatementNotFound)));
        }

        if (normalized == "pdf")
        {
            return Result.Success(new BankStatementExportFile(
                RenderPdf(statement), "application/pdf", $"bank-statement-{statement.Id:N}.pdf"));
        }

        return Result.Success(new BankStatementExportFile(
            Encoding.UTF8.GetBytes(ToCsv(statement)),
            "text/csv",
            $"bank-statement-{statement.Id:N}.csv"));
    }

    private async Task TryAutoMatchAsync(
        Guid tenantId,
        BankStatement statement,
        IReadOnlyList<BankStatementLine> lines,
        Guid actorId,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        var unmatched = lines.Where(x => !x.IsMatched).OrderBy(x => x.LineNumber).ToList();
        if (unmatched.Count == 0)
        {
            return;
        }

        var payables = await db.Payables
            .Where(x => x.TenantId == tenantId && x.Paid && x.PaidDate != null)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        var receivables = await db.Receivables
            .Where(x => x.TenantId == tenantId && x.Received && x.ReceivedDate != null)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        var allLines = await db.BankStatementLines
            .Where(x => x.TenantId == tenantId)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        var usedPayables = allLines
            .Where(x => x.MatchedPayableId.HasValue)
            .Select(x => x.MatchedPayableId!.Value)
            .ToHashSet();
        var usedReceivables = allLines
            .Where(x => x.MatchedReceivableId.HasValue)
            .Select(x => x.MatchedReceivableId!.Value)
            .ToHashSet();

        foreach (var line in unmatched)
        {
            if (line.Amount < 0m)
            {
                var candidates = payables.Where(p =>
                        !usedPayables.Contains(p.Id) &&
                        string.Equals(p.Currency, statement.Currency, StringComparison.OrdinalIgnoreCase) &&
                        p.PaidAmountBase == -line.Amount &&
                        p.PaidDate.HasValue &&
                        Math.Abs(p.PaidDate.Value.DayNumber - line.TransactionDate.DayNumber) <= AutoMatchDayTolerance)
                    .ToList();

                if (candidates.Count == 1)
                {
                    line.AutoMatchPayable(candidates[0].Id, actorId, now);
                    usedPayables.Add(candidates[0].Id);
                }
            }
            else
            {
                var candidates = receivables.Where(r =>
                        !usedReceivables.Contains(r.Id) &&
                        string.Equals(r.Currency, statement.Currency, StringComparison.OrdinalIgnoreCase) &&
                        r.ReceivedAmountBase == line.Amount &&
                        r.ReceivedDate.HasValue &&
                        Math.Abs(r.ReceivedDate.Value.DayNumber - line.TransactionDate.DayNumber) <= AutoMatchDayTolerance)
                    .ToList();

                if (candidates.Count == 1)
                {
                    line.AutoMatchReceivable(candidates[0].Id, actorId, now);
                    usedReceivables.Add(candidates[0].Id);
                }
            }
        }
    }

    private async Task<List<BankStatementLine>> LoadLinesAsync(
        Guid tenantId,
        Guid statementId,
        CancellationToken cancellationToken) =>
        await db.BankStatementLines
            .Where(x => x.TenantId == tenantId && x.StatementId == statementId)
            .OrderBy(x => x.LineNumber).ThenBy(x => x.Id)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

    private static BankStatementDto ToDto(BankStatement statement, IReadOnlyList<BankStatementLine> lines) =>
        new(
            statement.Id,
            statement.BankAccountId,
            statement.StatementReference,
            statement.FileName,
            statement.StatementDate,
            statement.Currency,
            statement.OpeningBalance,
            statement.ClosingBalance,
            statement.NetAmount,
            statement.ComputedClosingBalance,
            statement.Variance,
            statement.IsReconciled,
            statement.LineCount,
            statement.ImportedBy,
            statement.ImportedAt,
            lines.OrderBy(x => x.LineNumber).ThenBy(x => x.Id).Select(ToLineDto).ToArray());

    private static BankStatementLineDto ToLineDto(BankStatementLine line) =>
        new(
            line.Id,
            line.StatementId,
            line.LineNumber,
            line.TransactionDate,
            line.Description,
            line.Reference,
            line.Amount,
            line.MatchedPayableId,
            line.MatchedReceivableId,
            line.MatchType,
            line.MatchedAt,
            line.MatchedBy);

    private static string ToCsv(BankStatementDto statement)
    {
        var builder = new StringBuilder();
        builder.AppendLine("StatementId,Line,Date,Description,Reference,Amount,MatchedPayableId,MatchedReceivableId,MatchType");
        foreach (var line in statement.Lines)
        {
            builder.Append(Csv(statement.Id.ToString()));
            builder.Append(',').Append(line.LineNumber.ToString(CultureInfo.InvariantCulture));
            builder.Append(',').Append(Csv(line.TransactionDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)));
            builder.Append(',').Append(Csv(line.Description));
            builder.Append(',').Append(Csv(line.Reference));
            builder.Append(',').Append(line.Amount.ToString(CultureInfo.InvariantCulture));
            builder.Append(',').Append(Csv(line.MatchedPayableId?.ToString()));
            builder.Append(',').Append(Csv(line.MatchedReceivableId?.ToString()));
            builder.Append(',').Append(Csv(line.MatchType));
            builder.AppendLine();
        }

        return builder.ToString();
    }

    private static string Csv(string? value)
    {
        if (string.IsNullOrEmpty(value))
        {
            return string.Empty;
        }

        return value.Contains('"') || value.Contains(',') || value.Contains('\n') || value.Contains('\r')
            ? "\"" + value.Replace("\"", "\"\"", StringComparison.Ordinal) + "\""
            : value;
    }

    private static byte[] RenderPdf(BankStatementDto statement)
    {
        EnsurePdfLicense();
        var document = Document.Create(container =>
        {
            container.Page(page =>
            {
                page.Size(PageSizes.A4);
                page.Margin(28);
                page.DefaultTextStyle(style => style.FontSize(9));
                page.Content().Column(column =>
                {
                    column.Item().Text("Bank Statement").FontSize(18).SemiBold();
                    column.Item().Text($"Statement: {statement.Id}");
                    column.Item().Text($"Bank account: {statement.BankAccountId}");
                    column.Item().Text($"Date: {statement.StatementDate:yyyy-MM-dd}  Currency: {statement.Currency}");
                    column.Item().Text($"Opening balance: {Money(statement.OpeningBalance)}");
                    column.Item().Text($"Net movement: {Money(statement.NetAmount)}");
                    column.Item().Text($"Closing balance: {Money(statement.ClosingBalance)}");
                    column.Item().Text($"Computed closing: {Money(statement.ComputedClosingBalance)}");
                    column.Item().Text($"Variance: {Money(statement.Variance)} ({(statement.IsReconciled ? "reconciled" : "not reconciled")})");

                    column.Item().PaddingTop(8).Table(table =>
                    {
                        table.ColumnsDefinition(columns =>
                        {
                            columns.ConstantColumn(24);
                            columns.RelativeColumn(1.2f);
                            columns.RelativeColumn(3);
                            columns.RelativeColumn(1.5f);
                            columns.RelativeColumn(1.2f);
                        });

                        table.Header(header =>
                        {
                            foreach (var title in PdfLineHeaders)
                            {
                                header.Cell().Background(Colors.Grey.Lighten3).Padding(4).Text(title);
                            }
                        });

                        foreach (var line in statement.Lines)
                        {
                            table.Cell().Padding(4).Text(line.LineNumber.ToString(CultureInfo.InvariantCulture));
                            table.Cell().Padding(4).Text(line.TransactionDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
                            table.Cell().Padding(4).Text(line.Description);
                            table.Cell().Padding(4).Text(line.Reference ?? string.Empty);
                            table.Cell().Padding(4).Text(Money(line.Amount));
                        }
                    });
                });
                page.Footer().AlignCenter().Text(text =>
                {
                    text.Span("Page ");
                    text.CurrentPageNumber();
                    text.Span(" of ");
                    text.TotalPages();
                });
            });
        });

        return document.GeneratePdf();
    }

    private static void EnsurePdfLicense()
    {
        if (_pdfLicenseConfigured)
        {
            return;
        }

        lock (PdfLicenseLock)
        {
            if (!_pdfLicenseConfigured)
            {
                QuestPDF.Settings.License = LicenseType.Community;
                _pdfLicenseConfigured = true;
            }
        }
    }

    private static string Money(decimal value) =>
        value.ToString("0.0000", CultureInfo.InvariantCulture);

    private static Result<BankStatementDto> Failure(Error error) =>
        Result.Failure<BankStatementDto>(error);
}
