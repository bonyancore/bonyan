using Construction.Core.Contracts;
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

    public async Task<Result> ValidatePrecisionAsync(
        decimal qty,
        string unitCode,
        CancellationToken ct = default)
    {
        var normalized = (unitCode ?? string.Empty).Trim().ToLowerInvariant();
        var decimals = await db.Units
            .Where(u => u.Code == normalized)
            .Select(u => (int?)u.QuantityDecimals)
            .SingleOrDefaultAsync(ct)
            .ConfigureAwait(false);

        if (decimals is null)
        {
            return Result.Failure(Error.NotFound(CoreErrorCodes.UnitNotFound, $"Unit '{unitCode}' was not found."));
        }

        // decimal has at most 28 decimals, which Math.Round also enforces.
        return Math.Round(qty, Math.Min(decimals.Value, 28)) == qty
            ? Result.Success()
            : Result.Failure(Error.Validation(
                CoreErrorCodes.QuantityPrecisionExceeded,
                $"Unit '{normalized}' allows at most {decimals.Value} decimal places."));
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
