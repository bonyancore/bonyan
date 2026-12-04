using System.Runtime.ExceptionServices;
using System.Text.RegularExpressions;
using Construction.Kernel.Tenancy;
using Construction.Platform.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.Logging;
using Npgsql;

namespace Construction.Platform.Infrastructure.Audit;

public sealed record AuditBackfillOrchestrationResult(
    string PreContractMigrationId,
    string ContractMigrationId,
    bool ContractAlreadyApplied,
    AuditBackfillSummary? BackfillSummary,
    bool RecoveredFromInterruptedHandoff = false);

public sealed record AuditOwnershipState(
    string DeploymentRole,
    bool DeploymentIsSuperuser,
    string? AuditTableOwner,
    string? GuardFunctionOwner,
    bool MigratorHasSchemaUsage,
    bool MigratorHasSchemaCreate,
    bool MigratorHasTenantsSelect,
    bool BackfillSelectTargetsMigrator,
    bool BackfillUpdateTargetsMigrator)
{
    public bool IsInterruptedHandoff(string migratorRole) =>
        string.Equals(AuditTableOwner, migratorRole, StringComparison.Ordinal)
        || string.Equals(GuardFunctionOwner, migratorRole, StringComparison.Ordinal)
        || BackfillSelectTargetsMigrator
        || BackfillUpdateTargetsMigrator;
}

/// <summary>
/// Explicit one-shot orchestrator for the PLT-109 Expand -> Backfill -> Contract lifecycle.
/// - Enforces PostgreSQL 17 ownership transfer rules (current-owner USAGE, target-owner SET, and target-owner schema CREATE)
///   independently for both <c>platform.audit_log</c> and <c>platform.guard_audit_log()</c> in both forward and restore directions
///   before executing any ownership-changing DDL.
/// - Detects and safely recovers from interrupted handoffs (e.g., SIGKILL/OOM/host crash).
/// - Revokes only temporary grants added by the orchestrator itself, preserving baseline initdb grants.
/// - Guarantees that <c>dryRun: true</c> never applies migrations, alters ownership, or modifies grants/policies.
/// </summary>
public sealed class AuditChainBackfillOrchestrator(
    AuditChainBackfillRunner backfillRunner,
    ILogger<AuditChainBackfillOrchestrator> logger)
{
    public const string ExpandMigrationId = "20261202010000_AddAuditLogHashChainColumns";
    public const string ContractMigrationId = "20261202020000_EnforceAuditLogHashChainConstraints";

    private readonly AuditChainBackfillRunner _backfillRunner =
        backfillRunner ?? throw new ArgumentNullException(nameof(backfillRunner));
    private readonly ILogger<AuditChainBackfillOrchestrator> _logger =
        logger ?? throw new ArgumentNullException(nameof(logger));

    public Task<AuditBackfillOrchestrationResult> ExecuteAsync(
        string deploymentConnectionString,
        string migratorConnectionString,
        bool dryRun = false,
        CancellationToken cancellationToken = default)
    {
        return ExecuteWithDbContextFactoryAsync(
            deploymentConnectionString,
            migratorConnectionString,
            static connStr =>
            {
                var options = new DbContextOptionsBuilder<PlatformDbContext>()
                    .UseNpgsql(
                        connStr,
                        npgsql => npgsql.MigrationsHistoryTable(
                            "__ef_migrations_history",
                            PlatformDbContext.Schema))
                    .UseSnakeCaseNamingConvention()
                    .Options;
                return new PlatformDbContext(options, new OrchestratorNullTenantContext());
            },
            dryRun,
            cancellationToken: cancellationToken);
    }

    public async Task<AuditBackfillOrchestrationResult> ExecuteWithDbContextFactoryAsync(
        string deploymentConnectionString,
        string migratorConnectionString,
        Func<string, DbContext> dbContextFactory,
        bool dryRun = false,
        Func<string, bool, bool, CancellationToken, Task<AuditBackfillSummary>>? backfillExecutor = null,
        Func<CancellationToken, Task>? beforeRestoreHook = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(deploymentConnectionString);
        ArgumentException.ThrowIfNullOrWhiteSpace(migratorConnectionString);
        ArgumentNullException.ThrowIfNull(dbContextFactory);

        await using var deployCtx = dbContextFactory(deploymentConnectionString);
        var migrationsAssembly = deployCtx.GetService<IMigrationsAssembly>();
        var migrator = deployCtx.GetService<IMigrator>();

        var orderedMigrationIds = migrationsAssembly.Migrations.Keys.ToList();
        var contractIndex = orderedMigrationIds.IndexOf(ContractMigrationId);
        if (contractIndex <= 0)
        {
            throw new InvalidOperationException(
                $"Cannot locate '{ContractMigrationId}' with a preceding migration in {deployCtx.GetType().Name}.");
        }

        var preContractMigrationId = orderedMigrationIds[contractIndex - 1];
        var appliedMigrations = (await deployCtx.Database
            .GetAppliedMigrationsAsync(cancellationToken)
            .ConfigureAwait(false))
            .ToHashSet(StringComparer.Ordinal);

        if (appliedMigrations.Contains(ContractMigrationId))
        {
            if (_logger.IsEnabled(LogLevel.Information))
            {
                _logger.LogInformation(
                    "PLT-109 contract migration {ContractMigrationId} is already applied; skipping Expand -> Backfill -> Contract.",
                    ContractMigrationId);
            }

            return new AuditBackfillOrchestrationResult(
                PreContractMigrationId: preContractMigrationId,
                ContractMigrationId: ContractMigrationId,
                ContractAlreadyApplied: true,
                BackfillSummary: null);
        }

        var migratorRole = await ResolveCurrentUserAsync(migratorConnectionString, cancellationToken)
            .ConfigureAwait(false);
        var initialState = await InspectOwnershipStateAsync(deploymentConnectionString, migratorRole, cancellationToken)
            .ConfigureAwait(false);

        if (string.Equals(initialState.DeploymentRole, migratorRole, StringComparison.Ordinal))
        {
            throw new InvalidOperationException(
                "Deployment connection and restricted migrator connection must use distinct database roles.");
        }

        if (string.Equals(initialState.DeploymentRole, "app", StringComparison.Ordinal))
        {
            throw new InvalidOperationException(
                "Deployment connection cannot execute as runtime application role 'app'. Configure ConnectionStrings:Migrations with the deployment identity.");
        }

        // Strict non-mutating dry-run: NEVER apply migrations, change ownership, or alter grants/policies.
        if (dryRun)
        {
            if (!appliedMigrations.Contains(ExpandMigrationId))
            {
                throw new InvalidOperationException(
                    $"Non-mutating dry-run cannot execute before '{ExpandMigrationId}' is applied. " +
                    "Dry-run never applies EF Core migrations, modifies grants, or transfers ownership.");
            }

            if (!string.Equals(initialState.AuditTableOwner, migratorRole, StringComparison.Ordinal)
                || !initialState.BackfillSelectTargetsMigrator
                || !initialState.BackfillUpdateTargetsMigrator)
            {
                throw new InvalidOperationException(
                    $"Non-mutating dry-run requires platform.audit_log ownership and temporary backfill policies to already target '{migratorRole}'. " +
                    "Dry-run refuses to alter ownership, grants, or policies.");
            }

            var dryRunExec = backfillExecutor ?? _backfillRunner.RunAsync;
            var drySummary = await dryRunExec(migratorConnectionString, true, true, cancellationToken)
                .ConfigureAwait(false);

            if (_logger.IsEnabled(LogLevel.Information))
            {
                _logger.LogInformation(
                    "Non-mutating dry-run completed (TenantsScanned={TenantsScanned}, RowsUpdated={RowsUpdated}).",
                    drySummary.TenantsScanned,
                    drySummary.RowsUpdated);
            }

            return new AuditBackfillOrchestrationResult(
                PreContractMigrationId: preContractMigrationId,
                ContractMigrationId: ContractMigrationId,
                ContractAlreadyApplied: false,
                BackfillSummary: drySummary);
        }

        // Detect and safely recover from an interrupted handoff (e.g., previous SIGKILL/OOM/host crash).
        var recovered = false;
        if (initialState.AuditTableOwner is not null && initialState.IsInterruptedHandoff(migratorRole))
        {
            if (_logger.IsEnabled(LogLevel.Warning))
            {
                _logger.LogWarning(
                    "Detected interrupted PLT-109 handoff (AuditTableOwner={TableOwner}, GuardFunctionOwner={FunctionOwner}). Attempting idempotent recovery to {DeploymentRole}.",
                    initialState.AuditTableOwner,
                    initialState.GuardFunctionOwner,
                    initialState.DeploymentRole);
            }

            await RecoverInterruptedHandoffAsync(
                deploymentConnectionString,
                migratorRole,
                initialState.DeploymentRole,
                initialState.DeploymentRole,
                cancellationToken).ConfigureAwait(false);
            recovered = true;
        }

        if (_logger.IsEnabled(LogLevel.Information))
        {
            _logger.LogInformation(
                "Applying Platform migrations up to {PreContractMigrationId} using deployment identity.",
                preContractMigrationId);
        }

        await migrator.MigrateAsync(preContractMigrationId, cancellationToken).ConfigureAwait(false);

        // Inspect post-Expand ownership and pre-existing grants before transferring ownership.
        var preHandoffState = await InspectOwnershipStateAsync(deploymentConnectionString, migratorRole, cancellationToken)
            .ConfigureAwait(false);

        if (preHandoffState.AuditTableOwner is null || preHandoffState.GuardFunctionOwner is null)
        {
            throw new InvalidOperationException(
                "platform.audit_log or platform.guard_audit_log() does not exist after pre-Contract migrations.");
        }

        var originalTableOwner = preHandoffState.AuditTableOwner;
        var originalFunctionOwner = preHandoffState.GuardFunctionOwner;

        // Validate BOTH forward AND restoration ownership transfer paths under PostgreSQL 17 rules
        // BEFORE executing any ownership-changing DDL statement.
        await ValidateOwnershipTransferAsync(
            deploymentConnectionString,
            "platform.audit_log (forward handoff)",
            currentOwner: originalTableOwner,
            targetOwner: migratorRole,
            dbaGuidance: null,
            cancellationToken).ConfigureAwait(false);

        await ValidateOwnershipTransferAsync(
            deploymentConnectionString,
            "platform.audit_log (post-backfill restoration)",
            currentOwner: migratorRole,
            targetOwner: originalTableOwner,
            dbaGuidance: null,
            cancellationToken).ConfigureAwait(false);

        await ValidateOwnershipTransferAsync(
            deploymentConnectionString,
            "platform.guard_audit_log() (forward handoff)",
            currentOwner: originalFunctionOwner,
            targetOwner: migratorRole,
            dbaGuidance: null,
            cancellationToken).ConfigureAwait(false);

        await ValidateOwnershipTransferAsync(
            deploymentConnectionString,
            "platform.guard_audit_log() (post-backfill restoration)",
            currentOwner: migratorRole,
            targetOwner: originalFunctionOwner,
            dbaGuidance: null,
            cancellationToken).ConfigureAwait(false);

        var grantSchemaUsage = !preHandoffState.MigratorHasSchemaUsage;
        var grantTenantsSelect = !preHandoffState.MigratorHasTenantsSelect;

        await TransferAuditOwnershipTransactionalAsync(
            deploymentConnectionString,
            targetTableOwner: migratorRole,
            targetFunctionOwner: migratorRole,
            targetPolicyRole: migratorRole,
            grantSchemaUsageToRole: grantSchemaUsage ? migratorRole : null,
            grantTenantsSelectToRole: grantTenantsSelect ? migratorRole : null,
            revokeSchemaUsageFromRole: null,
            revokeTenantsSelectFromRole: null,
            cancellationToken).ConfigureAwait(false);

        AuditBackfillSummary summary;
        Exception? primaryException = null;
        Exception? restoreException = null;
        try
        {
            var runExec = backfillExecutor ?? _backfillRunner.RunAsync;
            summary = await runExec(migratorConnectionString, false, true, cancellationToken)
                .ConfigureAwait(false);

            if (_logger.IsEnabled(LogLevel.Information))
            {
                _logger.LogInformation(
                    "AuditChainBackfillRunner completed (DryRun={DryRun}, TenantsScanned={TenantsScanned}, TenantsBackfilled={TenantsBackfilled}, RowsUpdated={RowsUpdated}).",
                    summary.DryRun,
                    summary.TenantsScanned,
                    summary.TenantsBackfilled,
                    summary.RowsUpdated);
            }
        }
        catch (Exception ex)
        {
            primaryException = ex;
            throw;
        }
        finally
        {
            try
            {
                if (beforeRestoreHook is not null)
                {
                    await beforeRestoreHook(CancellationToken.None).ConfigureAwait(false);
                }

                await TransferAuditOwnershipTransactionalAsync(
                    deploymentConnectionString,
                    targetTableOwner: originalTableOwner,
                    targetFunctionOwner: originalFunctionOwner,
                    targetPolicyRole: originalTableOwner,
                    grantSchemaUsageToRole: null,
                    grantTenantsSelectToRole: null,
                    revokeSchemaUsageFromRole: grantSchemaUsage ? migratorRole : null,
                    revokeTenantsSelectFromRole: grantTenantsSelect ? migratorRole : null,
                    CancellationToken.None).ConfigureAwait(false);
            }
            catch (Exception restoreEx)
            {
                if (_logger.IsEnabled(LogLevel.Error))
                {
                    _logger.LogError(
                        restoreEx,
                        "Failed to restore ownership of platform.audit_log (expected owner '{TableOwner}') and platform.guard_audit_log() (expected owner '{FunctionOwner}') after backfill. Manual recovery: re-run --run-audit-backfill or execute ALTER TABLE platform.audit_log OWNER TO \"{TableOwner}\" and ALTER FUNCTION platform.guard_audit_log() OWNER TO \"{FunctionOwner}\".",
                        originalTableOwner,
                        originalFunctionOwner,
                        originalTableOwner,
                        originalFunctionOwner);
                }

                if (primaryException is null)
                {
                    restoreException = restoreEx;
                }
            }
        }

        if (restoreException is not null)
        {
            ExceptionDispatchInfo.Capture(restoreException).Throw();
        }

        if (_logger.IsEnabled(LogLevel.Information))
        {
            _logger.LogInformation(
                "Applying PLT-109 contract migration {ContractMigrationId} using deployment identity.",
                ContractMigrationId);
        }

        await migrator.MigrateAsync(ContractMigrationId, cancellationToken).ConfigureAwait(false);

        return new AuditBackfillOrchestrationResult(
            PreContractMigrationId: preContractMigrationId,
            ContractMigrationId: ContractMigrationId,
            ContractAlreadyApplied: false,
            BackfillSummary: summary,
            RecoveredFromInterruptedHandoff: recovered);
    }

    public static Task<AuditOwnershipState> RecoverInterruptedHandoffAsync(
        string deploymentConnectionString,
        string migratorRole,
        string expectedRestoreOwner,
        CancellationToken cancellationToken = default) =>
        RecoverInterruptedHandoffAsync(
            deploymentConnectionString,
            migratorRole,
            expectedRestoreOwner,
            expectedRestoreOwner,
            cancellationToken);

    /// <summary>
    /// Explicit, idempotent recovery path for an interrupted handoff (e.g., SIGKILL, OOM, or host crash
    /// after ownership was transferred to <paramref name="migratorRole"/>). Validates PostgreSQL 17
    /// current-owner USAGE, target-owner SET, and target-owner schema CREATE privileges independently for
    /// <c>platform.audit_log</c> and <c>platform.guard_audit_log()</c> before opening the recovery transaction.
    /// </summary>
    public static async Task<AuditOwnershipState> RecoverInterruptedHandoffAsync(
        string deploymentConnectionString,
        string migratorRole,
        string expectedTableOwner,
        string expectedFunctionOwner,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(deploymentConnectionString);
        ValidateIdentifier(migratorRole);
        ValidateIdentifier(expectedTableOwner);
        ValidateIdentifier(expectedFunctionOwner);

        var before = await InspectOwnershipStateAsync(deploymentConnectionString, migratorRole, cancellationToken)
            .ConfigureAwait(false);

        if (before.AuditTableOwner is null || before.GuardFunctionOwner is null)
        {
            return before;
        }

        if (!before.IsInterruptedHandoff(migratorRole))
        {
            return before;
        }

        var dbaGuidance =
            $"DBA action required: ALTER TABLE platform.audit_log OWNER TO {QuoteIdentifier(expectedTableOwner)}; " +
            $"ALTER FUNCTION platform.guard_audit_log() OWNER TO {QuoteIdentifier(expectedFunctionOwner)};";

        // Validate PostgreSQL 17 authorization for BOTH objects BEFORE opening any recovery transaction or DDL.
        await ValidateOwnershipTransferAsync(
            deploymentConnectionString,
            "platform.audit_log (crash recovery)",
            currentOwner: before.AuditTableOwner,
            targetOwner: expectedTableOwner,
            dbaGuidance: dbaGuidance,
            cancellationToken).ConfigureAwait(false);

        await ValidateOwnershipTransferAsync(
            deploymentConnectionString,
            "platform.guard_audit_log() (crash recovery)",
            currentOwner: before.GuardFunctionOwner,
            targetOwner: expectedFunctionOwner,
            dbaGuidance: dbaGuidance,
            cancellationToken).ConfigureAwait(false);

        await TransferAuditOwnershipTransactionalAsync(
            deploymentConnectionString,
            targetTableOwner: expectedTableOwner,
            targetFunctionOwner: expectedFunctionOwner,
            targetPolicyRole: expectedTableOwner,
            grantSchemaUsageToRole: null,
            grantTenantsSelectToRole: null,
            revokeSchemaUsageFromRole: null,
            revokeTenantsSelectFromRole: null,
            cancellationToken).ConfigureAwait(false);

        var after = await InspectOwnershipStateAsync(deploymentConnectionString, migratorRole, cancellationToken)
            .ConfigureAwait(false);

        if (!string.Equals(after.AuditTableOwner, expectedTableOwner, StringComparison.Ordinal)
            || !string.Equals(after.GuardFunctionOwner, expectedFunctionOwner, StringComparison.Ordinal)
            || after.BackfillSelectTargetsMigrator
            || after.BackfillUpdateTargetsMigrator)
        {
            throw new InvalidOperationException(
                $"Post-recovery verification failed: expected table owner '{expectedTableOwner}' and function owner '{expectedFunctionOwner}', " +
                $"observed table owner '{after.AuditTableOwner}' and function owner '{after.GuardFunctionOwner}'.");
        }

        return after;
    }

    /// <summary>
    /// Validates PostgreSQL 17 ownership transfer authorization for <paramref name="currentOwner"/> -&gt;
    /// <paramref name="targetOwner"/> before any DDL executes:
    /// superusers bypass; non-superusers must hold USAGE on <paramref name="currentOwner"/>, SET on
    /// <paramref name="targetOwner"/>, and <paramref name="targetOwner"/> must hold CREATE on schema <c>platform</c>.
    /// </summary>
    public static async Task ValidateOwnershipTransferAsync(
        string deploymentConnectionString,
        string objectDescription,
        string currentOwner,
        string targetOwner,
        string? dbaGuidance = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(deploymentConnectionString);
        ValidateIdentifier(currentOwner);
        ValidateIdentifier(targetOwner);

        await using var conn = new NpgsqlConnection(deploymentConnectionString);
        await conn.OpenAsync(cancellationToken).ConfigureAwait(false);
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            SELECT
                current_user,
                (SELECT r.rolsuper FROM pg_catalog.pg_roles r WHERE r.rolname = current_user) AS is_super,
                EXISTS (SELECT 1 FROM pg_catalog.pg_roles r WHERE r.rolname = @currentOwner) AS current_exists,
                EXISTS (SELECT 1 FROM pg_catalog.pg_roles r WHERE r.rolname = @targetOwner) AS target_exists,
                CASE
                    WHEN EXISTS (SELECT 1 FROM pg_catalog.pg_roles r WHERE r.rolname = @currentOwner)
                    THEN pg_has_role(current_user, @currentOwner, 'USAGE')
                    ELSE false
                END AS has_current_usage,
                CASE
                    WHEN EXISTS (SELECT 1 FROM pg_catalog.pg_roles r WHERE r.rolname = @targetOwner)
                    THEN pg_has_role(current_user, @targetOwner, 'SET')
                    ELSE false
                END AS has_target_set,
                CASE
                    WHEN EXISTS (SELECT 1 FROM pg_catalog.pg_namespace WHERE nspname = 'platform')
                     AND EXISTS (SELECT 1 FROM pg_catalog.pg_roles r WHERE r.rolname = @targetOwner)
                    THEN has_schema_privilege(@targetOwner, 'platform', 'CREATE')
                    ELSE false
                END AS target_has_schema_create;
            """;
        cmd.Parameters.AddWithValue("currentOwner", currentOwner);
        cmd.Parameters.AddWithValue("targetOwner", targetOwner);

        await using var reader = await cmd.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        if (!await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            throw new InvalidOperationException($"Failed to validate PostgreSQL ownership transfer authorization for {objectDescription}.");
        }

        var deploymentRole = reader.GetString(0);
        var isSuper = reader.GetBoolean(1);
        var currentExists = reader.GetBoolean(2);
        var targetExists = reader.GetBoolean(3);
        var hasCurrentUsage = reader.GetBoolean(4);
        var hasTargetSet = reader.GetBoolean(5);
        var targetHasSchemaCreate = reader.GetBoolean(6);

        var suffix = string.IsNullOrWhiteSpace(dbaGuidance) ? string.Empty : $" {dbaGuidance}";

        if (!currentExists)
        {
            throw new InvalidOperationException(
                $"Cannot transfer ownership of {objectDescription}: current owner role '{currentOwner}' does not exist.{suffix}");
        }

        if (!targetExists)
        {
            throw new InvalidOperationException(
                $"Cannot transfer ownership of {objectDescription}: target owner role '{targetOwner}' does not exist.{suffix}");
        }

        if (isSuper)
        {
            return;
        }

        if (!hasCurrentUsage)
        {
            throw new InvalidOperationException(
                $"Cannot transfer ownership of {objectDescription}: non-superuser deployment role '{deploymentRole}' lacks USAGE privilege on current owner '{currentOwner}'.{suffix}");
        }

        if (!hasTargetSet)
        {
            throw new InvalidOperationException(
                $"Cannot transfer ownership of {objectDescription}: non-superuser deployment role '{deploymentRole}' lacks SET privilege on target owner '{targetOwner}'.{suffix}");
        }

        if (!targetHasSchemaCreate)
        {
            throw new InvalidOperationException(
                $"Cannot transfer ownership of {objectDescription}: target owner '{targetOwner}' lacks CREATE privilege on schema 'platform'.{suffix}");
        }
    }

    public static async Task<AuditOwnershipState> InspectOwnershipStateAsync(
        string deploymentConnectionString,
        string migratorRole,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(deploymentConnectionString);
        ValidateIdentifier(migratorRole);

        await using var conn = new NpgsqlConnection(deploymentConnectionString);
        await conn.OpenAsync(cancellationToken).ConfigureAwait(false);
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            SELECT
                current_user,
                (SELECT r.rolsuper FROM pg_catalog.pg_roles r WHERE r.rolname = current_user) AS is_super,
                (
                    SELECT pg_get_userbyid(c.relowner)
                      FROM pg_catalog.pg_class c
                      JOIN pg_catalog.pg_namespace n ON n.oid = c.relnamespace
                     WHERE n.nspname = 'platform' AND c.relname = 'audit_log'
                ) AS table_owner,
                (
                    SELECT pg_get_userbyid(p.proowner)
                      FROM pg_catalog.pg_proc p
                      JOIN pg_catalog.pg_namespace n ON n.oid = p.pronamespace
                     WHERE n.nspname = 'platform' AND p.proname = 'guard_audit_log' AND p.pronargs = 0
                ) AS func_owner,
                CASE
                    WHEN EXISTS (SELECT 1 FROM pg_catalog.pg_namespace WHERE nspname = 'platform')
                     AND EXISTS (SELECT 1 FROM pg_catalog.pg_roles WHERE rolname = @migRole)
                    THEN has_schema_privilege(@migRole, 'platform', 'USAGE')
                    ELSE false
                END AS has_schema_usage,
                CASE
                    WHEN EXISTS (SELECT 1 FROM pg_catalog.pg_namespace WHERE nspname = 'platform')
                     AND EXISTS (SELECT 1 FROM pg_catalog.pg_roles WHERE rolname = @migRole)
                    THEN has_schema_privilege(@migRole, 'platform', 'CREATE')
                    ELSE false
                END AS has_schema_create,
                CASE
                    WHEN to_regclass('platform.tenants') IS NOT NULL
                     AND EXISTS (SELECT 1 FROM pg_catalog.pg_roles WHERE rolname = @migRole)
                    THEN has_table_privilege(@migRole, 'platform.tenants', 'SELECT')
                    ELSE false
                END AS has_tenants_select,
                EXISTS (
                    SELECT 1 FROM pg_catalog.pg_policies
                     WHERE schemaname = 'platform'
                       AND tablename = 'audit_log'
                       AND policyname = 'ti_platform_audit_log_backfill_select'
                       AND @migRole = ANY(roles)
                ) AS select_targets_mig,
                EXISTS (
                    SELECT 1 FROM pg_catalog.pg_policies
                     WHERE schemaname = 'platform'
                       AND tablename = 'audit_log'
                       AND policyname = 'ti_platform_audit_log_backfill_update'
                       AND @migRole = ANY(roles)
                ) AS update_targets_mig;
            """;
        cmd.Parameters.AddWithValue("migRole", migratorRole);

        await using var reader = await cmd.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        if (!await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            throw new InvalidOperationException("Failed to inspect PostgreSQL audit ownership state.");
        }

        return new AuditOwnershipState(
            DeploymentRole: reader.GetString(0),
            DeploymentIsSuperuser: reader.GetBoolean(1),
            AuditTableOwner: reader.IsDBNull(2) ? null : reader.GetString(2),
            GuardFunctionOwner: reader.IsDBNull(3) ? null : reader.GetString(3),
            MigratorHasSchemaUsage: reader.GetBoolean(4),
            MigratorHasSchemaCreate: reader.GetBoolean(5),
            MigratorHasTenantsSelect: reader.GetBoolean(6),
            BackfillSelectTargetsMigrator: reader.GetBoolean(7),
            BackfillUpdateTargetsMigrator: reader.GetBoolean(8));
    }

    private static async Task<string> ResolveCurrentUserAsync(
        string connectionString,
        CancellationToken cancellationToken)
    {
        await using var conn = new NpgsqlConnection(connectionString);
        await conn.OpenAsync(cancellationToken).ConfigureAwait(false);
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT current_user;";
        var role = (string)(await cmd.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("Failed to resolve PostgreSQL current_user."));
        ValidateIdentifier(role);
        return role;
    }

    private static async Task TransferAuditOwnershipTransactionalAsync(
        string deploymentConnectionString,
        string targetTableOwner,
        string targetFunctionOwner,
        string targetPolicyRole,
        string? grantSchemaUsageToRole,
        string? grantTenantsSelectToRole,
        string? revokeSchemaUsageFromRole,
        string? revokeTenantsSelectFromRole,
        CancellationToken cancellationToken)
    {
        ValidateIdentifier(targetTableOwner);
        ValidateIdentifier(targetFunctionOwner);
        ValidateIdentifier(targetPolicyRole);
        if (grantSchemaUsageToRole is not null) ValidateIdentifier(grantSchemaUsageToRole);
        if (grantTenantsSelectToRole is not null) ValidateIdentifier(grantTenantsSelectToRole);
        if (revokeSchemaUsageFromRole is not null) ValidateIdentifier(revokeSchemaUsageFromRole);
        if (revokeTenantsSelectFromRole is not null) ValidateIdentifier(revokeTenantsSelectFromRole);

        await using var conn = new NpgsqlConnection(deploymentConnectionString);
        await conn.OpenAsync(cancellationToken).ConfigureAwait(false);
        await using var tx = await conn.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);

        var statements = new List<string>();
        if (grantSchemaUsageToRole is not null)
        {
            statements.Add($"GRANT USAGE ON SCHEMA platform TO {QuoteIdentifier(grantSchemaUsageToRole)};");
        }

        if (grantTenantsSelectToRole is not null)
        {
            statements.Add($"GRANT SELECT ON TABLE platform.tenants TO {QuoteIdentifier(grantTenantsSelectToRole)};");
        }

        statements.Add($"ALTER TABLE platform.audit_log OWNER TO {QuoteIdentifier(targetTableOwner)};");
        statements.Add($"ALTER FUNCTION platform.guard_audit_log() OWNER TO {QuoteIdentifier(targetFunctionOwner)};");

        var quotedPolicyRole = QuoteIdentifier(targetPolicyRole);
        statements.Add($"""
            DO $$
            BEGIN
                IF EXISTS (SELECT 1 FROM pg_policies WHERE schemaname = 'platform' AND tablename = 'audit_log' AND policyname = 'ti_platform_audit_log_backfill_select') THEN
                    EXECUTE 'ALTER POLICY ti_platform_audit_log_backfill_select ON platform.audit_log TO {quotedPolicyRole}';
                END IF;
                IF EXISTS (SELECT 1 FROM pg_policies WHERE schemaname = 'platform' AND tablename = 'audit_log' AND policyname = 'ti_platform_audit_log_backfill_update') THEN
                    EXECUTE 'ALTER POLICY ti_platform_audit_log_backfill_update ON platform.audit_log TO {quotedPolicyRole}';
                END IF;
            END $$;
            """);

        if (revokeTenantsSelectFromRole is not null)
        {
            statements.Add($"REVOKE SELECT ON TABLE platform.tenants FROM {QuoteIdentifier(revokeTenantsSelectFromRole)};");
        }

        if (revokeSchemaUsageFromRole is not null)
        {
            statements.Add($"REVOKE USAGE ON SCHEMA platform FROM {QuoteIdentifier(revokeSchemaUsageFromRole)};");
        }

        await using (var cmd = conn.CreateCommand())
        {
            cmd.Transaction = tx;
            cmd.CommandText = string.Join(Environment.NewLine, statements);
            await cmd.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
        }

        await tx.CommitAsync(cancellationToken).ConfigureAwait(false);
    }

    private static string QuoteIdentifier(string identifier) =>
        $"\"{identifier.Replace("\"", "\"\"", StringComparison.Ordinal)}\"";

    private static void ValidateIdentifier(string identifier)
    {
        if (string.IsNullOrWhiteSpace(identifier)
            || !identifier.All(c => char.IsLetterOrDigit(c) || c == '_' || c == '-'))
        {
            throw new InvalidOperationException($"Unsafe PostgreSQL role identifier '{identifier}'.");
        }
    }

    public static string SanitizeErrorMessage(string? message)
    {
        if (string.IsNullOrWhiteSpace(message))
        {
            return "An unexpected error occurred.";
        }

        return Regex.Replace(
            message,
            @"(?i)(Password|Pwd|User Id|Username)\s*=\s*[^;""'\s]+",
            "$1=***");
    }

    private sealed class OrchestratorNullTenantContext : ITenantContext
    {
        public bool HasTenant => false;
        public TenantId Current => throw new InvalidOperationException("Ambient tenant context is not available during backfill orchestration.");
    }
}
