using Construction.Core.Contracts.Dtos;
using Construction.Core.Core.Application.Ports;
using Construction.Core.Infrastructure.Persistence;
using Construction.Kernel;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace Construction.Tenant.Isolation.Tests.Seed;

public sealed record CoreSeedResult(
    Guid ProjectId,
    Guid DeletableProjectId,
    Guid WorkPackageId,
    Guid CostCodeId,
    Guid ZoneId,
    Guid UnitId,
    string FromUnitCode,
    string ToUnitCode,
    Guid MaterialCategoryId,
    Guid MaterialId,
    Guid PartyId,
    Guid PartyDuplicateCandidateId,
    Guid PartyMergeLogId,
    Guid TradeId,
    Guid TradeTemplateId);

public static class CoreTenantSeeder
{
    public static async Task<CoreSeedResult> SeedAsync(
        TenantIsolationFixture fixture,
        Guid tenantId,
        Guid adminUserId,
        Guid approverUserId,
        string marker,
        CancellationToken ct = default)
    {
        // 1. Seed Core master data (units, cost codes, trades, templates) via ISeedService.
        await fixture.InTenantScopeAsync(tenantId, async sp =>
        {
            var res = await sp.GetRequiredService<ISeedService>().RunAsync(adminUserId, ct: ct);
            if (!res.IsSuccess)
            {
                throw new InvalidOperationException($"Core seed failed: {res.Error.Code} {res.Error.Message}");
            }
        });

        // 2. Parties (client + duplicate candidate).
        Guid partyId = Guid.Empty;
        Guid secondPartyId = Guid.Empty;
        await fixture.InTenantScopeAsync(tenantId, async sp =>
        {
            var parties = sp.GetRequiredService<IPartyService>();
            var p1 = Ok(await parties.CreateAsync(
                adminUserId,
                new CreatePartyRequest("company", "EG", NameEn: $"Client {marker}", Roles: ["client", "supplier"]),
                ct));
            if (p1.Status == "pending_review")
            {
                Ok(await parties.ApproveAsync(p1.Id, approverUserId, ct));
            }

            partyId = p1.Id;
        });

        await fixture.InTenantScopeAsync(tenantId, async sp =>
        {
            var parties = sp.GetRequiredService<IPartyService>();
            var p2 = Ok(await parties.CreateAsync(
                adminUserId,
                new CreatePartyRequest("company", "EG", NameEn: $"Dup {marker}", Roles: ["supplier"]),
                ct));
            if (p2.Status == "pending_review")
            {
                Ok(await parties.ApproveAsync(p2.Id, approverUserId, ct));
            }

            secondPartyId = p2.Id;
        });

        // 3. Projects (primary + childless deletable project for raw SQL positive DELETE control).
        Guid projectId = Guid.Empty;
        Guid deletableProjectId = Guid.Empty;
        Guid zoneId = Guid.Empty;
        Guid workPackageId = Guid.Empty;
        Guid costCodeId = Guid.Empty;
        Guid tradeId = Guid.Empty;
        Guid tradeTemplateId = Guid.Empty;

        await fixture.InTenantScopeAsync(tenantId, async sp =>
        {
            var projects = sp.GetRequiredService<IProjectService>();
            var p = Ok(await projects.CreateAsync(
                adminUserId,
                new CreateProjectRequest(
                    $"مشروع {marker}",
                    "commercial",
                    "EGP",
                    NameEn: $"Project {marker}",
                    ClientPartyId: partyId,
                    PlannedStartDate: new DateOnly(2026, 1, 1),
                    PlannedEndDate: new DateOnly(2026, 12, 31)),
                ct));
            if (p.Status == "draft")
            {
                Ok(await projects.StartSetupAsync(p.Id, adminUserId, ct: ct));
            }

            projectId = p.Id;
        });

        await fixture.InTenantScopeAsync(tenantId, async sp =>
        {
            var projects = sp.GetRequiredService<IProjectService>();
            var delP = Ok(await projects.CreateAsync(
                adminUserId,
                new CreateProjectRequest(
                    $"حذف {marker}",
                    "commercial",
                    "EGP",
                    NameEn: $"Deletable {marker}",
                    ClientPartyId: partyId),
                ct));
            deletableProjectId = delP.Id;
        });

        await fixture.InTenantScopeAsync(tenantId, async sp =>
        {
            var zones = sp.GetRequiredService<IZoneService>();
            var building = Ok(await zones.CreateAsync(
                adminUserId,
                new CreateZoneRequest(projectId, $"B-{marker[..6]}", $"مبنى {marker}", "building", 1, NameEn: $"Bldg {marker}"),
                ct));
            zoneId = building.Id;
        });

        await fixture.InTenantScopeAsync(tenantId, async sp =>
        {
            var tradeSvc = sp.GetRequiredService<ITradeService>();
            var trades = Ok(await tradeSvc.ListTradesAsync(ct: ct));
            if (trades.Count == 0)
            {
                throw new InvalidOperationException($"Core seed produced no trades for tenant '{tenantId}'.");
            }

            var trade = trades[0];
            tradeId = trade.Id;

            var templates = Ok(await tradeSvc.ListTemplatesAsync(ct: ct));
            if (templates.Count == 0)
            {
                throw new InvalidOperationException($"Core seed produced no trade templates for tenant '{tenantId}'.");
            }

            tradeTemplateId = templates[0].Id;

            var wp = Ok(await sp.GetRequiredService<IWorkPackageService>().CreateAsync(
                adminUserId,
                new CreateWorkPackageRequest(
                    projectId,
                    trade.Id,
                    $"حزمة {marker}",
                    $"WP {marker}",
                    trade.DefaultProgressMethod,
                    trade.IsTimeRelated),
                ct));
            workPackageId = wp.Id;

            var coreDb = sp.GetRequiredService<CoreDbContext>();
            costCodeId = (await coreDb.CostCodes.AsNoTracking()
                .Where(c => c.IsActive && c.IsPostable && (c.TradeId == null || c.TradeId == trade.Id))
                .OrderBy(c => c.Code)
                .FirstAsync(ct)).Id;
        });

        await fixture.InTenantScopeAsync(tenantId, async sp =>
        {
            Ok(await sp.GetRequiredService<IWorkPackageService>().SetCostCodesAsync(
                workPackageId, adminUserId, new SetWorkPackageCostCodesRequest([costCodeId], costCodeId), ct));
        });

        await fixture.InTenantScopeAsync(tenantId, async sp =>
        {
            Ok(await sp.GetRequiredService<IProjectService>().ActivateAsync(
                projectId,
                adminUserId,
                new ActivateProjectRequest(new DateOnly(2026, 1, 1), "isolation seed", Override: true),
                mayOverrideBlockers: true,
                ct: ct));
        });

        // 4. Material category, material, unit, and unit conversion.
        Guid materialCategoryId = Guid.Empty;
        Guid materialId = Guid.Empty;
        Guid unitId = Guid.Empty;

        await fixture.InTenantScopeAsync(tenantId, async sp =>
        {
            var matSvc = sp.GetRequiredService<IMaterialService>();
            var cat = Ok(await matSvc.CreateCategoryAsync(
                adminUserId,
                new CreateMaterialCategoryRequest($"C{marker[..6]}", $"فئة {marker}", $"Cat {marker}", 30, "low", 1),
                ct));
            materialCategoryId = cat.Id;
        });

        await fixture.InTenantScopeAsync(tenantId, async sp =>
        {
            var matSvc = sp.GetRequiredService<IMaterialService>();
            var mat = Ok(await matSvc.CreateAsync(
                adminUserId,
                new CreateMaterialRequest(materialCategoryId, $"مادة {marker}", $"Material {marker}", "t"),
                creatorCanApprove: true,
                ct));
            materialId = mat.Id;

            var coreDb = sp.GetRequiredService<CoreDbContext>();
            unitId = (await coreDb.Units.AsNoTracking().FirstAsync(u => u.Code == "t", ct)).Id;
        });

        await fixture.InTenantScopeAsync(tenantId, async sp =>
        {
            Ok(await sp.GetRequiredService<IUnitService>().AddConversionAsync(
                adminUserId,
                new CreateUnitConversionRequest("bag", "t", 0.05m, "pack", MaterialId: materialId),
                ct));
        });

        // 5. Seed party duplicate candidate & merge log via admin SQL so duplicate/merge GET endpoints have records.
        Guid dupCandidateId;
        var mergeLogId = Guid.NewGuid();
        await using (var adminConn = await fixture.OpenAdminConnectionAsync(ct))
        {
            // PartyService.CreateAsync runs soft duplicate detection (BR-COR-25), so a matching candidate
            // on (tenant_id, party_a_id, party_b_id, match_type) may legitimately already exist.
            // Insert with DO NOTHING and fall back to SELECT so existing business state is never mutated.
            dupCandidateId = await EnsurePartyDuplicateCandidateAsync(
                adminConn,
                tenantId,
                partyId,
                secondPartyId,
                ct: ct);

            await using (var mergeCmd = new NpgsqlCommand(
                """
                INSERT INTO core.merge_log
                    (id, tenant_id, entity_type, from_id, to_id, merged_by, merged_at, reason, repointed_counts, undo_until)
                VALUES
                    (@mlId, @tid, 'party', @p2, @p1, @actor, now(), @reason, '{}'::jsonb, now() + interval '7 days');
                """,
                adminConn))
            {
                mergeCmd.Parameters.AddWithValue("mlId", mergeLogId);
                mergeCmd.Parameters.AddWithValue("tid", tenantId);
                mergeCmd.Parameters.AddWithValue("p1", partyId);
                mergeCmd.Parameters.AddWithValue("p2", secondPartyId);
                mergeCmd.Parameters.AddWithValue("actor", adminUserId);
                mergeCmd.Parameters.AddWithValue("reason", $"Merge {marker}");
                await mergeCmd.ExecuteNonQueryAsync(ct);
            }

            // Seed one tax code with a rate and one exchange rate so resolve endpoints have data.
            var taxCodeId = Guid.NewGuid();
            await using (var masterCmd = new NpgsqlCommand(
                """
                INSERT INTO core.tax_codes
                    (id, tenant_id, code, name_ar, name_en, tax_type, applies_to, is_recoverable, is_default, is_active, created_at, created_by, updated_at, updated_by)
                SELECT @tid0, @tid, 'VAT14', 'ضريبة القيمة المضافة', 'VAT 14%', 'vat', 'both', true, false, true, now(), @actor, now(), @actor
                WHERE NOT EXISTS (SELECT 1 FROM core.tax_codes WHERE tenant_id = @tid AND code = 'VAT14');

                INSERT INTO core.tax_code_rates
                    (id, tenant_id, tax_code_id, rate_percent, effective_from, effective_to, created_at, created_by, updated_at, updated_by)
                SELECT @rateId, @tid, tc.id, 14, DATE '2026-01-01', NULL, now(), @actor, now(), @actor
                FROM core.tax_codes tc
                WHERE tc.tenant_id = @tid AND tc.code = 'VAT14'
                  AND NOT EXISTS (
                      SELECT 1 FROM core.tax_code_rates r
                      WHERE r.tenant_id = @tid AND r.tax_code_id = tc.id);

                INSERT INTO core.exchange_rates
                    (id, tenant_id, from_currency, to_currency, rate_type, rate, rate_date, valid_to_date, source_kind, reference, project_id, created_at, created_by, updated_at, updated_by)
                SELECT @fxId, @tid, 'USD', 'EGP', 'spot', 48.5, DATE '2026-06-01', NULL, 'manual', NULL, NULL, now(), @actor, now(), @actor
                WHERE NOT EXISTS (
                    SELECT 1 FROM core.exchange_rates
                    WHERE tenant_id = @tid AND from_currency = 'USD' AND to_currency = 'EGP' AND rate_type = 'spot' AND rate_date = DATE '2026-06-01');
                """,
                adminConn))
            {
                masterCmd.Parameters.AddWithValue("tid0", taxCodeId);
                masterCmd.Parameters.AddWithValue("tid", tenantId);
                masterCmd.Parameters.AddWithValue("actor", adminUserId);
                masterCmd.Parameters.AddWithValue("rateId", Guid.NewGuid());
                masterCmd.Parameters.AddWithValue("fxId", Guid.NewGuid());
                await masterCmd.ExecuteNonQueryAsync(ct);
            }
        }

        return new CoreSeedResult(
            projectId,
            deletableProjectId,
            workPackageId,
            costCodeId,
            zoneId,
            unitId,
            "bag",
            "t",
            materialCategoryId,
            materialId,
            partyId,
            dupCandidateId,
            mergeLogId,
            tradeId,
            tradeTemplateId);
    }

    internal static async Task<Guid> EnsurePartyDuplicateCandidateAsync(
        NpgsqlConnection adminConn,
        Guid tenantId,
        Guid firstPartyId,
        Guid secondPartyId,
        NpgsqlTransaction? transaction = null,
        CancellationToken ct = default)
    {
        const string matchType = "name_similar";

        // Normalize pair ordering to satisfy ck_party_duplicate_candidates_order (party_a_id < party_b_id).
        var (partyAId, partyBId) = firstPartyId.CompareTo(secondPartyId) < 0
            ? (firstPartyId, secondPartyId)
            : (secondPartyId, firstPartyId);

        var candidateId = Guid.NewGuid();
        await using (var insertCmd = new NpgsqlCommand(
            """
            INSERT INTO core.party_duplicate_candidates
                (id, tenant_id, party_a_id, party_b_id, match_type, score, status)
            VALUES
                (@dupId, @tid, @partyA, @partyB, @matchType, 0.85, 'open')
            ON CONFLICT (tenant_id, party_a_id, party_b_id, match_type) DO NOTHING
            RETURNING id;
            """,
            adminConn,
            transaction))
        {
            insertCmd.Parameters.AddWithValue("dupId", candidateId);
            insertCmd.Parameters.AddWithValue("tid", tenantId);
            insertCmd.Parameters.AddWithValue("partyA", partyAId);
            insertCmd.Parameters.AddWithValue("partyB", partyBId);
            insertCmd.Parameters.AddWithValue("matchType", matchType);

            var insertedId = await insertCmd.ExecuteScalarAsync(ct);
            if (insertedId is Guid persistedId)
            {
                return persistedId;
            }
        }

        await using (var selectCmd = new NpgsqlCommand(
            """
            SELECT id
            FROM core.party_duplicate_candidates
            WHERE tenant_id = @tid
              AND party_a_id = @partyA
              AND party_b_id = @partyB
              AND match_type = @matchType;
            """,
            adminConn,
            transaction))
        {
            selectCmd.Parameters.AddWithValue("tid", tenantId);
            selectCmd.Parameters.AddWithValue("partyA", partyAId);
            selectCmd.Parameters.AddWithValue("partyB", partyBId);
            selectCmd.Parameters.AddWithValue("matchType", matchType);

            var existingId = await selectCmd.ExecuteScalarAsync(ct);
            if (existingId is Guid foundId)
            {
                return foundId;
            }
        }

        throw new InvalidOperationException(
            $"Failed to insert or retrieve core.party_duplicate_candidates row for tenant '{tenantId}', pair ({partyAId}, {partyBId}), match_type '{matchType}'.");
    }

    private static T Ok<T>(Result<T> result) =>
        result.IsSuccess
            ? result.Value
            : throw new InvalidOperationException($"{result.Error.Code}: {result.Error.Message}");
}
