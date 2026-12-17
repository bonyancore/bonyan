using Construction.Platform.Contracts;
using System.Text;
using System.Text.Json;
using Construction.Core.Contracts.Dtos;
using Construction.Core.Core.Application.Ports;
using Construction.Core.Core.Domain.Parties;
using Construction.Core.Core.Domain.WorkPackages;
using Construction.Core.Infrastructure.Persistence;
using Construction.Kernel.Tenancy;
using Construction.Platform.Core.Application.Imports;
using Construction.Platform.Core.Domain.Imports;
using Construction.Platform.Infrastructure.Imports;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Construction.Core.Integration.Tests.Persistence;

/// <summary>
/// COR-110: the Core import types against real PostgreSQL. Files are read by the platform's own reader and
/// the parsed values go through JSON before commit, as they do through <c>platform.import_rows</c>.
/// </summary>
[Trait("Category", "Integration")]
public sealed class MasterDataImportTests(CoreHttpPostgresFixture fixture)
    : IClassFixture<CoreHttpPostgresFixture>
{
    private static readonly Guid Actor = Guid.NewGuid();

    private WebApplicationFactory<Program> BuildFactory() =>
        new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Development");
            builder.ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(
                new Dictionary<string, string?> { ["ConnectionStrings:Default"] = fixture.AppConnectionString }));
        });

    private static async Task<TenantId> NewTenantAsync(IServiceProvider provider)
    {
        var (tenantId, _, _) = await CoreEndToEndHttpTests.SeedTenantUserAsync(provider);
        return TenantId.From(tenantId);
    }

    private static IServiceScope OpenTenantScope(IServiceProvider provider, TenantId tenant, out CoreDbContext db)
    {
        var scope = provider.CreateScope();
        scope.ServiceProvider.GetRequiredService<ITenantSetter>().SetTenant(tenant);
        db = scope.ServiceProvider.GetRequiredService<CoreDbContext>();
        return scope;
    }

    private sealed record DryRun(IReadOnlyList<ImportRowInput> Rows, IReadOnlyList<ImportValidationIssue> Issues)
    {
        /// <summary>The rows the platform would commit in skip-errors mode.</summary>
        public IReadOnlyList<ImportRowInput> Valid
        {
            get
            {
                var bad = Issues.Where(i => i.Severity == ImportSeverity.Error).Select(i => i.RowNo).ToHashSet();
                return Rows.Where(r => !bad.Contains(r.RowNo)).ToList();
            }
        }

        public bool Has(int rowNo, string code) => Issues.Any(i => i.RowNo == rowNo && i.Code == code);
    }

    private static async Task<DryRun> DryRunAsync(
        IServiceProvider provider, TenantId tenant, string type, params string[] lines)
    {
        using var scope = OpenTenantScope(provider, tenant, out _);
        var handler = Handler(scope, type);
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(string.Join('\n', lines)));
        var parsed = await new ImportFileReader().ReadAsync(
            stream, "text/csv", "file.csv", handler.Columns, null, handler.MaxRows);
        Assert.Empty(parsed.UnmappedRequiredColumns);

        var rows = parsed.Rows.Select(r => new ImportRowInput(r.RowNo, r.Cells, r.Parsed)).ToList();
        var result = await handler.ValidateAsync(rows, new ImportContext(tenant, Actor, null, ImportMode.SkipErrors, null));
        Assert.All(result.Issues, i => Assert.True(ImportErrorCodes.IsKnown(i.Code), i.Code));
        return new DryRun(rows, parsed.Issues.Concat(result.Issues).ToList());
    }

    private static async Task<IReadOnlyList<Guid>> CommitAsync(
        IServiceProvider provider, TenantId tenant, string type, IReadOnlyList<ImportRowInput> rows)
    {
        using var scope = OpenTenantScope(provider, tenant, out var db);
        var stored = rows.Select(r => r with
        {
            Parsed = JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(JsonSerializer.Serialize(r.Parsed))!
                .ToDictionary(p => p.Key, p => (object?)p.Value)
        }).ToList();

        await using var tx = await db.Database.BeginTransactionAsync();
        var ids = await Handler(scope, type).CommitChunkAsync(
            stored, new ImportContext(tenant, Actor, null, ImportMode.SkipErrors, null),
            db.Database.GetDbConnection(), tx.GetDbTransaction());
        await tx.CommitAsync();
        return ids;
    }

    private static IImportTypeHandler Handler(IServiceScope scope, string type) =>
        scope.ServiceProvider.GetServices<IImportTypeHandler>().Single(h => h.Code == type);

    private static async Task<T> QueryAsync<T>(
        IServiceProvider provider, TenantId tenant, Func<CoreDbContext, Task<T>> query)
    {
        using var scope = OpenTenantScope(provider, tenant, out var db);
        await using var tx = await db.Database.BeginTransactionAsync();
        return await query(db);
    }

    [DockerFact]
    public async Task EveryCoreTypeIsRegistered_WithItsOwnImportPermission()
    {
        await using var factory = BuildFactory();
        var tenant = await NewTenantAsync(factory.Services);
        using var scope = OpenTenantScope(factory.Services, tenant, out _);

        var types = scope.ServiceProvider.GetServices<IImportTypeHandler>()
            .Where(h => h.OwnerModule == "core")
            .ToDictionary(h => h.Code, h => h.PermissionCode);

        Assert.Equal("core.unit.import", types["core.units"]);
        Assert.Equal("core.cost_code.import", types["core.cost_codes"]);
        Assert.Equal("core.party.import", types["core.parties"]);
        Assert.Equal("core.material.import", types["core.materials"]);
        Assert.Equal("core.trade.import", types["core.trades"]);
    }

    [DockerFact]
    public async Task Trades_NeedAnExistingUnit_AndRejectDuplicateCodes()
    {
        await using var factory = BuildFactory();
        var tenant = await NewTenantAsync(factory.Services);
        var units = await DryRunAsync(
            factory.Services, tenant, "core.units", "code,nameAr,nameEn,dimension", "m2,متر مربع,Square metre,area");
        await CommitAsync(factory.Services, tenant, "core.units", units.Valid);

        string[] file =
        [
            "كود التخصص,الاسم بالعربية,الاسم بالإنجليزية,الوحدة الأساسية,الوحدة الثانوية,طريقة قياس التقدم,اختياري",
            "07,عزل,Waterproofing,m2,,quantity,no",
            "07,عزل مكرر,Duplicate,m2,,quantity,no",
            "08,نجارة,Carpentry,m3,,stage,yes",
            "09,حدادة,Steel,m2,m2,milestone,no",
            "10,دهان,Painting,m2,,WRONG,no"
        ];

        var dryRun = await DryRunAsync(factory.Services, tenant, "core.trades", file);

        Assert.True(dryRun.Has(3, "core.trade_code_duplicate"));
        Assert.True(dryRun.Has(4, "core.trade_unit_unknown"));
        Assert.True(dryRun.Has(5, "core.trade_unit_unknown"));
        Assert.True(dryRun.Has(6, "core.progress_method_invalid"));
        Assert.Equal([2], dryRun.Valid.Select(r => r.RowNo));

        await CommitAsync(factory.Services, tenant, "core.trades", dryRun.Valid);

        var trade = await QueryAsync(factory.Services, tenant, db => db.Trades.AsNoTracking().SingleAsync());
        Assert.Equal(("07", "m2", "quantity", true),
            (trade.Code, trade.PrimaryUnitCode, trade.DefaultProgressMethod.ToDbValue(), trade.IsEnabled));

        var again = await DryRunAsync(factory.Services, tenant, "core.trades", file[0], file[1]);
        Assert.True(again.Has(2, "core.trade_code_duplicate"));
    }

    [DockerFact]
    public async Task Units_ArabicHeaders_BaseUnitFromAnEarlierRow_AndBadRowsReported()
    {
        await using var factory = BuildFactory();
        var tenant = await NewTenantAsync(factory.Services);
        string[] file =
        [
            "كود الوحدة,الاسم بالعربية,الاسم بالإنجليزية,البعد,الوحدة الأساسية,معامل التحويل,الخانات العشرية",
            "kg,كيلوجرام,Kilogram,mass,,,3",
            "ton,طن,Ton,mass,kg,1000,3",
            "KG,مكرر,Duplicate,mass,,,2",
            "m,متر,Metre,distance,,,2",
            "gram,جرام,Gram,mass,ton,0.001,2",
            "bad,خطأ,Bad,mass,,,abc",
            "child,تابع,Child,mass,bad,2,2"
        ];

        var dryRun = await DryRunAsync(factory.Services, tenant, "core.units", file);

        Assert.True(dryRun.Has(4, "core.unit_code_duplicate"));
        Assert.True(dryRun.Has(5, "core.unit_dimension_invalid"));
        Assert.True(dryRun.Has(6, "core.unit_base_unit_invalid"));
        Assert.True(dryRun.Has(7, "import.number_unparseable"));
        Assert.True(dryRun.Has(8, "core.unit_base_unit_invalid"));
        Assert.Equal([2, 3], dryRun.Valid.Select(r => r.RowNo));

        await CommitAsync(factory.Services, tenant, "core.units", dryRun.Valid);

        var units = await QueryAsync(factory.Services, tenant, db => db.Units.AsNoTracking().ToListAsync());
        var ton = units.Single(u => u.Code == "ton");
        Assert.Equal(("kg", 1000m, 3), (ton.BaseUnitCode, ton.ToBaseFactor, ton.QuantityDecimals));
        Assert.All(units, u => Assert.Equal("import", u.Source));
        Assert.All(units, u => Assert.False(u.IsSystem));

        var again = await DryRunAsync(factory.Services, tenant, "core.units", file[0], file[1]);
        Assert.True(again.Has(2, "core.unit_code_duplicate"));
    }

    [DockerFact]
    public async Task CostCodes_TreeFromOneFile_AndChildrenOfRejectedRowsAreRejected()
    {
        await using var factory = BuildFactory();
        var tenant = await NewTenantAsync(factory.Services);
        string[] file =
        [
            "code,nameAr,nameEn,parentCode,category,isPostable,tradeCode",
            "07,مباني,Masonry,,,,",
            "M,مواد,Materials,07,,,",
            "010,طوب,Bricks,07.M,material,نعم,",
            "020,تحت ورقة,Under a leaf,07.M.010,material,yes,",
            "030,بدون فئة,No category,07.M,,yes,",
            "040,تحت مرفوض,Under rejected,07.M.030,material,no,",
            "050,تخصص غلط,Bad trade,07.M,material,yes,NOPE"
        ];

        var dryRun = await DryRunAsync(factory.Services, tenant, "core.cost_codes", file);

        Assert.True(dryRun.Has(5, "core.cost_code_is_postable"));
        Assert.True(dryRun.Has(6, "core.cost_code_category_required"));
        Assert.True(dryRun.Has(7, "core.cost_code_not_found"));
        Assert.True(dryRun.Has(8, "core.trade_not_found"));
        Assert.Equal([2, 3, 4], dryRun.Valid.Select(r => r.RowNo));

        await CommitAsync(factory.Services, tenant, "core.cost_codes", dryRun.Valid);

        var codes = await QueryAsync(factory.Services, tenant, db => db.CostCodes.AsNoTracking().ToListAsync());
        var leaf = codes.Single(c => c.Code == "07.M.010");
        Assert.Equal((3, "07.M.010", true, "import"), (leaf.Level, leaf.Path, leaf.IsPostable, leaf.Source));
        Assert.Equal(codes.Single(c => c.Code == "07.M").Id, leaf.ParentId);
        Assert.Equal(Actor, leaf.CreatedBy);

        // A second file can hang new codes under codes that are already stored.
        var second = await DryRunAsync(
            factory.Services, tenant, "core.cost_codes", file[0], "07.M.060,رمل,Sand,07.M,material,yes,");
        Assert.Empty(second.Issues);
        await CommitAsync(factory.Services, tenant, "core.cost_codes", second.Valid);
        Assert.Equal(4, await QueryAsync(factory.Services, tenant, db => db.CostCodes.CountAsync()));
    }

    [DockerFact]
    public async Task Parties_CreatedWithRolesIdentifiersAndContact_AndDuplicatesHandled()
    {
        await using var factory = BuildFactory();
        var tenant = await NewTenantAsync(factory.Services);
        string[] file =
        [
            "نوع الطرف,كود الدولة,الاسم بالعربية,الأدوار,رقم التسجيل الضريبي,اسم جهة الاتصال,هاتف جهة الاتصال,أيام السداد",
            "company,eg,النيل للمقاولات,\"supplier،subcontractor\",123-456-789,منى,01000000000,30",
            "company,EG,الدلتا للحديد,supplier,123456789,,,",
            "person,EG,طرف بنوع غلط,supplier,,,,",
            "company,EG,بدون اسم اتصال,supplier,,,01111111111,",
            "company,EG,النيل للمقاولات,client,,,,"
        ];

        var dryRun = await DryRunAsync(factory.Services, tenant, "core.parties", file);

        Assert.True(dryRun.Has(3, "core.party_duplicate_identifier"));
        Assert.True(dryRun.Has(4, "core.party_type_invalid"));
        Assert.True(dryRun.Has(5, "core.party_contact_name_required"));
        Assert.True(dryRun.Has(6, "core.party_duplicate_warning"));
        Assert.Equal([2, 6], dryRun.Valid.Select(r => r.RowNo));

        var ids = await CommitAsync(factory.Services, tenant, "core.parties", dryRun.Valid);

        var party = await QueryAsync(factory.Services, tenant, db => db.Parties.AsNoTracking()
            .Include(p => p.Roles).Include(p => p.Identifiers).Include(p => p.Contacts)
            .SingleAsync(p => p.Id == ids[0]));
        Assert.StartsWith("PTY", party.PartyNo, StringComparison.Ordinal);
        Assert.Equal(("EG", 30, "import"), (party.CountryCode, party.PaymentTermsDays, party.Source));
        Assert.Equal(PartyStatus.Active, party.Status);
        Assert.Equal(2, party.Roles.Count);
        Assert.Equal("123456789", Assert.Single(party.Identifiers).NormalizedValue);
        Assert.Equal("01000000000", Assert.Single(party.Contacts).Phone);

        // The two parties with the same name are queued for review.
        Assert.True(await QueryAsync(factory.Services, tenant, db => db.PartyDuplicateCandidates.AnyAsync()));

        var again = await DryRunAsync(factory.Services, tenant, "core.parties", file[0], file[1]);
        Assert.True(again.Has(2, "core.party_duplicate_identifier"));
        Assert.True(again.Has(2, "core.party_duplicate_warning"));
    }

    [DockerFact]
    public async Task Materials_ArabicHeaders_ValidRowsImported_AndMarkedAsImported()
    {
        await using var factory = BuildFactory();
        var tenant = await NewTenantAsync(factory.Services);
        var units = await DryRunAsync(
            factory.Services, tenant, "core.units", "code,nameAr,nameEn,dimension", "kg,كيلوجرام,Kilogram,mass");
        await CommitAsync(factory.Services, tenant, "core.units", units.Valid);
        using (var scope = OpenTenantScope(factory.Services, tenant, out _))
        {
            var category = await scope.ServiceProvider.GetRequiredService<IMaterialService>()
                .CreateCategoryAsync(Actor, new CreateMaterialCategoryRequest("CEM", "أسمنت", "Cement", 7, "high", 1));
            Assert.True(category.IsSuccess);
        }

        var dryRun = await DryRunAsync(
            factory.Services, tenant, "core.materials",
            "كود التصنيف,الاسم بالعربية,الاسم بالإنجليزية,وحدة القياس,أيام صلاحية السعر",
            "CEM,أسمنت بورتلاندي,Portland cement,kg,5",
            "CEM,أسمنت أبيض,White cement,litre,",
            "NOPE,رمل,Sand,kg,",
            "CEM,أسمنت مقاوم,Resistant cement,kg,0");

        Assert.True(dryRun.Has(3, "core.unit_not_found"));
        Assert.True(dryRun.Has(4, "core.material_category_not_found"));
        Assert.True(dryRun.Has(5, "core.material_validity_invalid"));
        Assert.All(dryRun.Issues, i => Assert.True(ImportErrorCodes.IsKnown(i.Code), i.Code));
        var ids = await CommitAsync(factory.Services, tenant, "core.materials", dryRun.Valid);

        var material = await QueryAsync(
            factory.Services, tenant, db => db.Materials.AsNoTracking().SingleAsync(m => m.Id == Assert.Single(ids)));
        Assert.Equal((5, "import"), (material.ValidityDaysOverride, material.Source));
    }

    [DockerFact]
    public async Task AnotherTenantSeesNothing_AndCannotUseTheRowsAsParents()
    {
        await using var factory = BuildFactory();
        var first = await NewTenantAsync(factory.Services);
        var second = await NewTenantAsync(factory.Services);
        const string header = "code,nameAr,nameEn,parentCode";

        var own = await DryRunAsync(factory.Services, first, "core.cost_codes", header, "90,جذر,Root,");
        await CommitAsync(factory.Services, first, "core.cost_codes", own.Valid);

        var other = await DryRunAsync(factory.Services, second, "core.cost_codes", header, "01,ابن,Child,90");

        Assert.True(other.Has(2, "core.cost_code_not_found"));
        Assert.Equal(0, await QueryAsync(factory.Services, second, db => db.CostCodes.CountAsync()));
    }

    [DockerFact]
    public async Task FailedChunk_LeavesNothingBehind()
    {
        await using var factory = BuildFactory();
        var tenant = await NewTenantAsync(factory.Services);
        const string header = "code,nameAr,nameEn,parentCode";
        var dryRun = await DryRunAsync(factory.Services, tenant, "core.cost_codes", header, "91,جذر,Root,");
        var orphan = new ImportRowInput(
            3,
            new Dictionary<string, string?> { ["code"] = "01", ["nameAr"] = "ي", ["nameEn"] = "Y", ["parentCode"] = "nope" },
            new Dictionary<string, object?>());

        await Assert.ThrowsAsync<InvalidOperationException>(() => CommitAsync(
            factory.Services, tenant, "core.cost_codes", [.. dryRun.Valid, orphan]));

        Assert.Equal(0, await QueryAsync(factory.Services, tenant, db => db.CostCodes.CountAsync()));
    }
}
