using Construction.Core.Contracts.Queries;
using Construction.Core.Core.Domain.Units;
using Construction.Core.Infrastructure.Persistence;
using Construction.Kernel;
using Microsoft.EntityFrameworkCore;

namespace Construction.Core.Infrastructure.Adapters;

internal sealed class UnitConverterAdapter(CoreDbContext db) : IUnitConverter
{
    public async Task<Result<decimal>> ConvertAsync(
        decimal qty,
        string fromCode,
        string toCode,
        Guid? materialId = null,
        CancellationToken ct = default)
    {
        var units = await db.Units
            .AsNoTracking()
            .ToListAsync(ct)
            .ConfigureAwait(false);

        var conversions = await db.UnitConversions
            .AsNoTracking()
            .ToListAsync(ct)
            .ConfigureAwait(false);

        var converter = new UnitConverter(units, conversions);
        return converter.Convert(qty, fromCode, toCode, materialId);
    }

    public async Task<bool> UnitExistsAsync(string code, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(code))
        {
            return false;
        }

        var normalized = code.Trim().ToLowerInvariant();
        return await db.Units
            .AnyAsync(u => u.Code == normalized && u.IsActive, ct)
            .ConfigureAwait(false);
    }
}
