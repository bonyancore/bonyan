using Npgsql;

namespace Construction.Api.Health;

public interface IDatabaseReadinessCheck
{
    Task<bool> IsReadyAsync(CancellationToken cancellationToken = default);
}

/// <summary>
/// Runs a real PostgreSQL <c>SELECT 1</c> probe with a short timeout. Any failure returns
/// <c>false</c> so the readiness endpoint answers 503 and never leaks connection details.
/// </summary>
public sealed class PostgresDatabaseReadinessCheck : IDatabaseReadinessCheck
{
    private static readonly TimeSpan ProbeTimeout = TimeSpan.FromSeconds(2);

    private readonly IConfiguration _configuration;

    public PostgresDatabaseReadinessCheck(IConfiguration configuration)
    {
        _configuration = configuration ?? throw new ArgumentNullException(nameof(configuration));
    }

    public async Task<bool> IsReadyAsync(CancellationToken cancellationToken = default)
    {
        var connectionString = _configuration.GetConnectionString("Default");
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            return false;
        }

        try
        {
            var builder = new NpgsqlConnectionStringBuilder(connectionString)
            {
                Timeout = 2,
                CommandTimeout = 2
            };

            await using var connection = new NpgsqlConnection(builder.ConnectionString);
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(ProbeTimeout);

            await connection.OpenAsync(timeout.Token).ConfigureAwait(false);
            await using var command = new NpgsqlCommand("SELECT 1", connection)
            {
                CommandTimeout = 2
            };
            var result = await command.ExecuteScalarAsync(timeout.Token).ConfigureAwait(false);
            return result is 1 or 1L;
        }
#pragma warning disable CA1031 // Readiness must fail closed on any connection or query error.
        catch (Exception)
        {
            return false;
        }
#pragma warning restore CA1031
    }
}
