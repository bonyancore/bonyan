using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace Construction.Platform.Infrastructure.Audit;

public sealed record AuditBackfillCliParseResult(
    bool IsBackfillCommand,
    bool IsValid,
    bool DryRun,
    string? ErrorMessage);

/// <summary>
/// Fail-closed CLI parser and runner for the PLT-109 one-shot audit backfill command.
/// Accepts strictly <c>--run-audit-backfill</c> and optional <c>--dry-run</c>.
/// </summary>
public static class AuditBackfillCli
{
    public const string RunFlag = "--run-audit-backfill";
    public const string DryRunFlag = "--dry-run";

    public static AuditBackfillCliParseResult ParseArgs(string[] args)
    {
        ArgumentNullException.ThrowIfNull(args);

        if (args.Length == 0)
        {
            return new AuditBackfillCliParseResult(false, true, false, null);
        }

        var hasRunFlag = args.Contains(RunFlag, StringComparer.Ordinal);
        var looksLikeBackfillIntent = hasRunFlag || args.Any(static a =>
            a.Contains("backfil", StringComparison.OrdinalIgnoreCase)
            || a.Contains("audit-back", StringComparison.OrdinalIgnoreCase)
            || a.Contains("dry-run", StringComparison.OrdinalIgnoreCase)
            || a.Contains("dryrun", StringComparison.OrdinalIgnoreCase));

        if (!looksLikeBackfillIntent)
        {
            return new AuditBackfillCliParseResult(false, true, false, null);
        }

        if (!hasRunFlag)
        {
            return new AuditBackfillCliParseResult(
                IsBackfillCommand: true,
                IsValid: false,
                DryRun: false,
                ErrorMessage: $"Invalid audit backfill arguments. Only '{RunFlag}' and optional '{DryRunFlag}' are supported.");
        }

        var runCount = 0;
        var dryRunCount = 0;
        foreach (var arg in args)
        {
            if (string.Equals(arg, RunFlag, StringComparison.Ordinal))
            {
                runCount++;
            }
            else if (string.Equals(arg, DryRunFlag, StringComparison.Ordinal))
            {
                dryRunCount++;
            }
            else
            {
                return new AuditBackfillCliParseResult(
                    IsBackfillCommand: true,
                    IsValid: false,
                    DryRun: false,
                    ErrorMessage: $"Unknown or unsupported argument '{arg}'. Only '{RunFlag}' and optional '{DryRunFlag}' are accepted.");
            }
        }

        if (runCount > 1 || dryRunCount > 1)
        {
            return new AuditBackfillCliParseResult(
                IsBackfillCommand: true,
                IsValid: false,
                DryRun: false,
                ErrorMessage: $"Duplicate flag detected. Only one '{RunFlag}' and at most one '{DryRunFlag}' are allowed.");
        }

        return new AuditBackfillCliParseResult(
            IsBackfillCommand: true,
            IsValid: true,
            DryRun: dryRunCount == 1,
            ErrorMessage: null);
    }

    public static async Task<int> ExecuteAsync(
        string[] args,
        IConfiguration configuration,
        TextWriter stdout,
        TextWriter stderr,
        Func<string, string, bool, CancellationToken, Task<AuditBackfillOrchestrationResult>>? orchestratorAction = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(args);
        ArgumentNullException.ThrowIfNull(configuration);
        ArgumentNullException.ThrowIfNull(stdout);
        ArgumentNullException.ThrowIfNull(stderr);

        var parsed = ParseArgs(args);
        if (!parsed.IsBackfillCommand)
        {
            return 0;
        }

        if (!parsed.IsValid)
        {
            await stderr.WriteLineAsync($"ERROR: {parsed.ErrorMessage}").ConfigureAwait(false);
            return 1;
        }

        var migrationsConn = configuration.GetConnectionString("Migrations");
        if (string.IsNullOrWhiteSpace(migrationsConn))
        {
            await stderr.WriteLineAsync(
                "ERROR: ConnectionStrings:Migrations must be explicitly configured (fallback to ConnectionStrings:Default is not permitted).")
                .ConfigureAwait(false);
            return 1;
        }

        var migratorConn = configuration.GetConnectionString("AuditMigrator");
        if (string.IsNullOrWhiteSpace(migratorConn))
        {
            await stderr.WriteLineAsync(
                "ERROR: ConnectionStrings:AuditMigrator must be explicitly configured for restricted cc_migrator backfill.")
                .ConfigureAwait(false);
            return 1;
        }

        try
        {
            AuditBackfillOrchestrationResult result;
            if (orchestratorAction is not null)
            {
                result = await orchestratorAction(migrationsConn, migratorConn, parsed.DryRun, cancellationToken)
                    .ConfigureAwait(false);
            }
            else
            {
                using var loggerFactory = LoggerFactory.Create(logging => logging.AddConsole());
                var runner = new AuditChainBackfillRunner(loggerFactory.CreateLogger<AuditChainBackfillRunner>());
                var orchestrator = new AuditChainBackfillOrchestrator(
                    runner,
                    loggerFactory.CreateLogger<AuditChainBackfillOrchestrator>());

                result = await orchestrator.ExecuteAsync(
                    migrationsConn,
                    migratorConn,
                    dryRun: parsed.DryRun,
                    cancellationToken: cancellationToken).ConfigureAwait(false);
            }

            await stdout.WriteLineAsync(
                $"Audit backfill orchestration complete (ContractAlreadyApplied={result.ContractAlreadyApplied}, DryRun={result.BackfillSummary?.DryRun ?? false}, Recovered={result.RecoveredFromInterruptedHandoff}, TenantsScanned={result.BackfillSummary?.TenantsScanned ?? 0}, RowsUpdated={result.BackfillSummary?.RowsUpdated ?? 0}).")
                .ConfigureAwait(false);
            return 0;
        }
        catch (Exception ex)
        {
            var sanitized = AuditChainBackfillOrchestrator.SanitizeErrorMessage(ex.Message);
            await stderr.WriteLineAsync($"ERROR: Audit backfill failed ({ex.GetType().Name}): {sanitized}")
                .ConfigureAwait(false);
            return 1;
        }
    }
}
