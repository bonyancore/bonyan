using Construction.Core.Contracts.Dtos;
using Construction.Core.Contracts.Queries;
using Construction.Core.Core.Application.Ports;
using Construction.Core.Infrastructure.Persistence;
using Construction.Kernel;
using Microsoft.EntityFrameworkCore;

namespace Construction.Core.Infrastructure.Application;

internal sealed class CoreHousekeepingService(
    CoreDbContext db,
    ReferenceUsageChecker checker) : ICoreHousekeepingService
{
    private static readonly string[] PartyKinds = ["company", "individual", "government"];
    private static readonly string[] ProjectTypes =
        ["residential", "commercial", "infrastructure", "industrial", "mixed_use"];

    public Task<Result<IReadOnlyList<ReferenceUsage>>> CheckReferenceUsageAsync(
        string entityType, Guid entityId, CancellationToken ct = default) =>
        checker.CheckAsync(entityType, entityId, ct);

    public async Task<CoreLookupsDto> GetLookupsAsync(CancellationToken ct = default)
    {
        var currencies = await db.Currencies.AsNoTracking()
            .Where(c => c.IsEnabled)
            .OrderBy(c => c.Code)
            .Select(c => new CoreLookupCurrencyDto(c.Code, c.NameAr, c.NameEn, c.Decimals))
            .ToListAsync(ct).ConfigureAwait(false);

        var units = await db.Units.AsNoTracking()
            .Where(u => u.IsActive)
            .OrderBy(u => u.SortOrder)
            .Select(u => new CoreLookupUnitDto(u.Code, u.NameAr, u.NameEn, u.Dimension.ToString()))
            .ToListAsync(ct).ConfigureAwait(false);

        var taxCodes = await db.TaxCodes.AsNoTracking()
            .Where(t => t.IsActive)
            .OrderBy(t => t.Code)
            .Select(t => new CoreLookupTaxCodeDto(t.Id, t.Code, t.NameAr, t.NameEn, t.TaxType))
            .ToListAsync(ct).ConfigureAwait(false);

        return new CoreLookupsDto(currencies, units, taxCodes, PartyKinds, ProjectTypes);
    }
}
