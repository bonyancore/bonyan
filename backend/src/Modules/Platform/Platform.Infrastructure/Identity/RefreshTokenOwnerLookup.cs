using System.Data;
using Construction.Platform.Core.Application.Identity;
using Construction.Platform.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Construction.Platform.Infrastructure.Identity;

/// <summary>
/// PLT-233 read-only refresh-token owner lookup. Uses a minimized SECURITY DEFINER
/// PostgreSQL function that selects only <c>tenant_id</c> and <c>user_id</c> with no
/// row lock and no token-state filtering.
/// </summary>
public sealed class RefreshTokenOwnerLookup : IRefreshTokenOwnerLookup
{
    private readonly PlatformDbContext _dbContext;

    public RefreshTokenOwnerLookup(PlatformDbContext dbContext)
    {
        _dbContext = dbContext ?? throw new ArgumentNullException(nameof(dbContext));
    }

    public async Task<RefreshTokenOwner?> FindOwnerAsync(
        string tokenHash,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(tokenHash))
        {
            return null;
        }

        var connection = _dbContext.Database.GetDbConnection();
        if (connection.State != ConnectionState.Open)
        {
            await connection.OpenAsync(cancellationToken);
        }

        await using var command = connection.CreateCommand();
        command.CommandText =
            "SELECT tenant_id, user_id FROM platform.lookup_refresh_token_owner(@hash)";
        var parameter = command.CreateParameter();
        parameter.ParameterName = "hash";
        parameter.Value = tokenHash;
        command.Parameters.Add(parameter);

        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        if (await reader.ReadAsync(cancellationToken))
        {
            return new RefreshTokenOwner(
                reader.GetGuid(0),
                reader.GetGuid(1));
        }

        return null;
    }
}
