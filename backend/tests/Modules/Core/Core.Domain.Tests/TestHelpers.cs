using Construction.Core.Infrastructure.Persistence;
using Construction.Kernel.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace Construction.Core.Domain.Tests;

public static class TestHelpers
{
    public static CoreDbContext CreateInMemoryContext(ITenantContext tenantContext)
    {
        var options = new DbContextOptionsBuilder<CoreDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .ConfigureWarnings(w => w.Ignore(InMemoryEventId.TransactionIgnoredWarning))
            .Options;

        return new CoreDbContext(options, tenantContext);
    }

    /// <summary>A work package needs an existing, enabled trade.</summary>
    public static void AddTrade(CoreDbContext db, TenantId tenantId, Guid tradeId, string code = "07") =>
        db.Trades.Add(Construction.Core.Core.Domain.Trades.Trade.Create(
            tradeId, tenantId, code, "عزل", "Waterproofing", "m2",
            Construction.Core.Core.Domain.WorkPackages.ProgressMethod.Quantity, 1));
}
