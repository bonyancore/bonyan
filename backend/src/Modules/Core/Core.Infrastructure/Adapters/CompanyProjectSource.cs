using Construction.Core.Contracts.Queries;
using Construction.Core.Core.Domain.Projects;
using Construction.Core.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Construction.Core.Infrastructure.Adapters;

public sealed class CompanyProjectSource(CoreDbContext db) : ICompanyProjectSource
{
    public async Task<string> GetBaseCurrencyAsync(CancellationToken ct = default)
    {
        var currency = await db.CompanySettings.AsNoTracking()
            .Select(x => x.BaseCurrency)
            .FirstOrDefaultAsync(ct)
            .ConfigureAwait(false);
        return string.IsNullOrWhiteSpace(currency) ? "EGP" : currency;
    }

    public async Task<IReadOnlyList<CompanyProjectRecord>> ListProjectsAsync(
        IReadOnlyCollection<Guid>? visibleProjectIds,
        string? status,
        string? search,
        CancellationToken ct = default)
    {
        var query =
            from p in db.Projects.AsNoTracking()
            join party in db.Parties.AsNoTracking() on p.ClientPartyId equals (Guid?)party.Id into parties
            from party in parties.DefaultIfEmpty()
            select new { Project = p, Party = party };

        if (visibleProjectIds is not null)
        {
            var ids = visibleProjectIds.ToHashSet();
            query = query.Where(x => ids.Contains(x.Project.Id));
        }

        if (!string.IsNullOrWhiteSpace(status) && Enum.TryParse<ProjectStatus>(status, true, out var parsedStatus))
        {
            query = query.Where(x => x.Project.Status == parsedStatus);
        }

        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim();
            var pattern = $"%{term}%";
            query = query.Where(x =>
                EF.Functions.ILike(x.Project.Code, pattern) ||
                EF.Functions.ILike(x.Project.NameAr, pattern) ||
                (x.Project.NameEn != null && EF.Functions.ILike(x.Project.NameEn, pattern)));
        }

        var rows = await query
            .OrderBy(x => x.Project.NameAr)
            .ThenBy(x => x.Project.Code)
            .ToListAsync(ct)
            .ConfigureAwait(false);

        return rows.Select(x => new CompanyProjectRecord(
            x.Project.Id,
            x.Project.Code,
            x.Project.NameAr,
            x.Project.NameEn,
            x.Project.Status.ToString().ToLowerInvariant(),
            x.Project.ProjectType.ToString().ToLowerInvariant(),
            x.Project.ContractCurrency,
            x.Project.ContractValueAmount,
            x.Party?.NameAr,
            x.Party?.NameEn,
            x.Project.City,
            x.Project.Governorate,
            x.Project.PlannedStartDate,
            x.Project.PlannedEndDate,
            new DateTimeOffset(DateTime.SpecifyKind(x.Project.UpdatedAt, DateTimeKind.Utc)))).ToList();
    }
}