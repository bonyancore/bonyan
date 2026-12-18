using System.Data;
using System.Data.Common;
using Construction.Platform.Contracts;
using Construction.Platform.Core.Domain.Identity;
using Construction.Platform.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Npgsql;
using NpgsqlTypes;

namespace Construction.Platform.Infrastructure.Portfolio;

internal sealed class PortfolioPlatformQuery(PlatformDbContext db) : IPortfolioPlatformQuery
{
    private PlatformDbContext Db { get; } = db;

    public async Task<IReadOnlyList<PortfolioActivityRecord>> ListActivityAsync(
        Guid tenantId,
        IReadOnlyCollection<Guid>? projectIds,
        DateTimeOffset from,
        DateTimeOffset to,
        int limit,
        CancellationToken ct = default)
    {
        var clampedLimit = Math.Clamp(limit, 1, 100);

        var conn = Db.Database.GetDbConnection();
        if (conn.State != ConnectionState.Open)
            await conn.OpenAsync(ct).ConfigureAwait(false);
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = projectIds is null
            ? """
                SELECT id, at, module_code, entity_type, entity_id, project_id, action, user_id
                FROM platform.audit_log
                WHERE tenant_id = @tenantId
                  AND at >= @from
                  AND at < @to
                ORDER BY at DESC, id DESC
                LIMIT @limit;
                """
            : """
                SELECT id, at, module_code, entity_type, entity_id, project_id, action, user_id
                FROM platform.audit_log
                WHERE tenant_id = @tenantId
                  AND at >= @from
                  AND at < @to
                  AND project_id = ANY(@projectIds)
                ORDER BY at DESC, id DESC
                LIMIT @limit;
                """;

        cmd.Parameters.Add(new NpgsqlParameter("tenantId", NpgsqlDbType.Uuid) { Value = tenantId });
        cmd.Parameters.Add(new NpgsqlParameter("from", NpgsqlDbType.TimestampTz) { Value = from });
        cmd.Parameters.Add(new NpgsqlParameter("to", NpgsqlDbType.TimestampTz) { Value = to });
        cmd.Parameters.Add(new NpgsqlParameter("limit", NpgsqlDbType.Integer) { Value = clampedLimit });
        if (projectIds is not null)
        {
            cmd.Parameters.Add(new NpgsqlParameter("projectIds", NpgsqlDbType.Array | NpgsqlDbType.Uuid)
            {
                Value = projectIds.ToArray()
            });
        }

        var result = new List<PortfolioActivityRecord>();
        await using var reader = await cmd.ExecuteReaderAsync(ct).ConfigureAwait(false);
        while (await reader.ReadAsync(ct).ConfigureAwait(false))
        {
            result.Add(new PortfolioActivityRecord(
                reader.GetGuid(0),
                reader.GetFieldValue<DateTimeOffset>(1),
                reader.GetString(2),
                reader.GetString(3),
                reader.IsDBNull(4) ? null : reader.GetGuid(4),
                reader.IsDBNull(5) ? null : reader.GetGuid(5),
                reader.GetString(6),
                reader.IsDBNull(7) ? null : reader.GetGuid(7)));
        }

        return result;
    }

    public async Task<IReadOnlyDictionary<Guid, DateTimeOffset>> GetLastActivityByProjectAsync(
        Guid tenantId,
        IReadOnlyCollection<Guid>? projectIds,
        CancellationToken ct = default)
    {
        var conn = Db.Database.GetDbConnection();
        if (conn.State != ConnectionState.Open)
            await conn.OpenAsync(ct).ConfigureAwait(false);
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = projectIds is null
            ? """
                SELECT project_id, MAX(at)
                FROM platform.audit_log
                WHERE tenant_id = @tenantId
                  AND project_id IS NOT NULL
                GROUP BY project_id;
                """
            : """
                SELECT project_id, MAX(at)
                FROM platform.audit_log
                WHERE tenant_id = @tenantId
                  AND project_id = ANY(@projectIds)
                GROUP BY project_id;
                """;

        cmd.Parameters.Add(new NpgsqlParameter("tenantId", NpgsqlDbType.Uuid) { Value = tenantId });
        if (projectIds is not null)
        {
            cmd.Parameters.Add(new NpgsqlParameter("projectIds", NpgsqlDbType.Array | NpgsqlDbType.Uuid)
            {
                Value = projectIds.ToArray()
            });
        }

        var result = new Dictionary<Guid, DateTimeOffset>();
        await using var reader = await cmd.ExecuteReaderAsync(ct).ConfigureAwait(false);
        while (await reader.ReadAsync(ct).ConfigureAwait(false))
        {
            var projectId = reader.GetGuid(0);
            var at = reader.GetFieldValue<DateTimeOffset>(1);
            result[projectId] = at;
        }

        return result;
    }

    public async Task<IReadOnlyDictionary<Guid, ProjectManagerRecord>> GetProjectManagersAsync(
        Guid tenantId,
        IReadOnlyCollection<Guid> projectIds,
        CancellationToken ct = default)
    {
        if (projectIds.Count == 0)
            return new Dictionary<Guid, ProjectManagerRecord>();

        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var idSet = projectIds.ToHashSet();

        var rows = await Db.ProjectMembers.AsNoTracking()
            .Where(pm => idSet.Contains(pm.ProjectId))
            .Join(Db.Users.AsNoTracking(),
                pm => pm.UserId,
                u => u.Id,
                (pm, u) => new { pm.ProjectId, u.FullNameAr, u.FullNameEn, pm.AddedAt, pm.RoleCodes, pm.EndedOn, pm.TenantId })
            .ToListAsync(ct)
            .ConfigureAwait(false);

        rows = rows.Where(x => x.TenantId.Value == tenantId
            && (x.EndedOn == null || x.EndedOn >= today)
            && x.RoleCodes.Contains("project_manager")).ToList();

        return rows
            .GroupBy(x => x.ProjectId)
            .ToDictionary(
                g => g.Key,
                g => {
                    var latest = g.OrderByDescending(x => x.AddedAt).First();
                    return new ProjectManagerRecord(latest.FullNameAr, latest.FullNameEn);
                });
    }

    private static Func<CancellationToken, Task<DbConnection>> CreateConnectionFactory(IConfiguration configuration)
    {
        var connStr = configuration.GetConnectionString("Default")
            ?? throw new InvalidOperationException("Connection string 'Default' is not configured.");
        return _ => Task.FromResult<DbConnection>(new NpgsqlConnection(connStr));
    }
}