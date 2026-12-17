using Construction.Platform.Contracts.Jobs;
using Microsoft.Extensions.Configuration;
using Npgsql;
using NpgsqlTypes;

namespace Construction.Platform.Infrastructure.Jobs.Runner;

/// <summary>
/// Purges <c>platform.processed_events</c> rows older than 30 days (PLT-202 retention).
/// </summary>
public sealed class ProcessedEventsPurgeJob(IConfiguration configuration) : IJob
{
    public const int BatchSize = 5_000;
    public static readonly TimeSpan Retention = TimeSpan.FromDays(30);

    private readonly string _connectionString = configuration.GetConnectionString("Default")
        ?? throw new InvalidOperationException("Connection string 'Default' is not configured.");

    public string ModuleCode => "platform";

    public string JobName => "platform_processed_events_purge";

    public string Queue => JobQueues.Default;

    public TimeSpan Timeout => TimeSpan.FromMinutes(2);

    public string? Cron => "30 3 * * *";

    public async Task RunAsync(JobContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);

        var cutoff = context.Clock.UtcNow - Retention;
        await using var connection = new NpgsqlConnection(_connectionString);
        await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);

        await using (var setTenant = connection.CreateCommand())
        {
            setTenant.Transaction = transaction;
            setTenant.CommandText = "SELECT set_config('app.tenant_id', @tenantId, true);";
            setTenant.Parameters.AddWithValue("tenantId", NpgsqlDbType.Text, context.TenantId.Value.ToString());
            await setTenant.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
        }

        await using (var delete = connection.CreateCommand())
        {
            delete.Transaction = transaction;
            delete.CommandText = """
                WITH doomed AS (
                    SELECT ctid
                    FROM platform.processed_events
                    WHERE tenant_id = @tenantId
                      AND processed_at < @cutoff
                    LIMIT @batchSize
                )
                DELETE FROM platform.processed_events p
                USING doomed
                WHERE p.ctid = doomed.ctid;
                """;
            delete.Parameters.AddWithValue("tenantId", NpgsqlDbType.Uuid, context.TenantId.Value);
            delete.Parameters.AddWithValue("cutoff", NpgsqlDbType.TimestampTz, cutoff);
            delete.Parameters.AddWithValue("batchSize", NpgsqlDbType.Integer, BatchSize);
            await delete.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
        }

        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
    }
}
