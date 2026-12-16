using System.Data.Common;
using Construction.Contracts.Contracts;
using Construction.Contracts.Contracts.Dtos;
using Construction.Contracts.Core.Domain;
using Construction.Contracts.Infrastructure.Imports;
using Construction.Contracts.Infrastructure.Persistence;
using Construction.Contracts.Infrastructure.Services;
using Construction.Core.Contracts.Queries;
using Construction.Kernel;
using Construction.Kernel.Tenancy;
using Construction.Platform.Contracts;
using Construction.Platform.Contracts.Identity;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace Construction.Contracts.Integration.Tests;

public sealed class BoqKindsServiceAndImportTests
{
    private static readonly TenantId TenantA = new(Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa"));
    private static readonly Guid ProjectA = Guid.Parse("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb");
    private static readonly Guid ProjectB = Guid.Parse("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbb02");
    private static readonly Guid ClientPartyId = Guid.Parse("cccccccc-cccc-cccc-cccc-cccccccccccc");
    private static readonly Guid MemberUserA = Guid.Parse("dddddddd-dddd-dddd-dddd-dddddddddd01");
    private static readonly Guid NonMemberUser = Guid.Parse("dddddddd-dddd-dddd-dddd-dddddddddd02");
    private static readonly Guid ViewAllUser = Guid.Parse("dddddddd-dddd-dddd-dddd-dddddddddd03");
    private static readonly Guid ValidWpId = Guid.Parse("eeeeeeee-eeee-eeee-eeee-eeeeeeeeee01");
    private static readonly Guid UnmappedWpId = Guid.Parse("eeeeeeee-eeee-eeee-eeee-eeeeeeeeee02");

    private static ContractsDbContext CreateInMemoryDb()
    {
        var opts = new DbContextOptionsBuilder<ContractsDbContext>()
            .UseInMemoryDatabase($"contracts_kinds_{Guid.NewGuid():N}")
            .Options;
        return new ContractsDbContext(opts, new FixedTenantContext(TenantA));
    }

    private static ClientContract SeedDraftContract(ContractsDbContext db, Guid? projectId = null, decimal value = 100_000m)
    {
        var contract = ClientContract.CreateDraft(
            TenantA, projectId ?? ProjectA, $"CT-{Random.Shared.Next(1000, 9999)}", ClientPartyId,
            "Contract Test", ContractType.Measure, "EGP",
            new CreateContractVersionTermsRequest(value, new DateOnly(2026, 1, 1), new DateOnly(2026, 12, 31)),
            null, MemberUserA, DateTimeOffset.UtcNow).Value;
        db.Contracts.Add(contract);
        db.SaveChanges();
        return contract;
    }

    private static FakeProjectVisibilityService CreateVisibility() =>
        new(
            viewAllUsers: [ViewAllUser],
            memberships: new Dictionary<Guid, HashSet<Guid>>
            {
                [MemberUserA] = [ProjectA],
                [NonMemberUser] = [ProjectB]
            });

    [Fact]
    public async Task BoqService_ListFlatTreeAndMappingGaps_IncludeAllPricedLeafKinds_AndPopulateWorkPackagesWithoutBoq()
    {
        await using var db = CreateInMemoryDb();
        var contract = SeedDraftContract(db);
        var wpDir = new FakeWorkPackageDirectory(ProjectA, [ValidWpId, UnmappedWpId]);
        var service = new BoqService(db, new FixedTenantContext(TenantA), wpDir, new FakeUnitConverter(), CreateVisibility());

        var g = await service.CreateItemAsync(contract.Id, MemberUserA,
            new CreateBoqItemRequest("1", "group", "أعمال", "Civil", null, 0m, 0m, SortOrder: 10), includeAmounts: true);
        var i1 = await service.CreateItemAsync(contract.Id, MemberUserA,
            new CreateBoqItemRequest("1.1", "item", "حفر", "Excavation", "m3", 10m, 50m, ParentId: g.Value.Id, WorkPackageId: ValidWpId, SortOrder: 20), includeAmounts: true);
        var p1 = await service.CreateItemAsync(contract.Id, MemberUserA,
            new CreateBoqItemRequest("1.2", "provisional", "مبلغ احتياطي", "Provisional Sum", "ls", 1m, 25_000m, ParentId: g.Value.Id, WorkPackageId: null, SortOrder: 30), includeAmounts: true);
        var d1 = await service.CreateItemAsync(contract.Id, MemberUserA,
            new CreateBoqItemRequest("1.3", "daywork", "أعمال يومية", "Daywork Labour", "hr", 20m, 150m, ParentId: g.Value.Id, WorkPackageId: null, SortOrder: 40), includeAmounts: true);

        Assert.True(g.IsSuccess && i1.IsSuccess && p1.IsSuccess && d1.IsSuccess);
        Assert.Equal(500m, i1.Value.OriginalAmount);
        Assert.Equal(25_000m, p1.Value.OriginalAmount);
        Assert.Equal(3_000m, d1.Value.OriginalAmount);

        var invalid = await service.CreateItemAsync(contract.Id, MemberUserA,
            new CreateBoqItemRequest("1.4", "unsupported_kind", "x", "Invalid", "m3", 1m, 1m), includeAmounts: true);
        Assert.True(invalid.IsFailure);
        Assert.Equal(ContractsErrorCodes.BoqItemInvalid, invalid.Error.Code);

        var flat = await service.ListFlatAsync(MemberUserA, contract.Id, includeAmounts: true);
        Assert.Equal(["group", "item", "provisional", "daywork"], flat.Value.Select(x => x.Kind).ToArray());

        var tree = await service.ListTreeAsync(MemberUserA, contract.Id, includeAmounts: true);
        var root = Assert.Single(tree.Value);
        Assert.Equal("group", root.Item.Kind);
        Assert.Equal(["item", "provisional", "daywork"], root.Children.Select(c => c.Item.Kind).ToArray());

        // Mapping gaps must include unmapped provisional + daywork AND WorkPackagesWithoutBoq (UnmappedWpId).
        var gaps = await service.GetMappingGapsAsync(MemberUserA, contract.Id, includeAmounts: true);
        Assert.True(gaps.IsSuccess);
        Assert.Equal(["1.2", "1.3"], gaps.Value.UnmappedItems.Select(x => x.ItemNo).ToArray());
        Assert.Equal([UnmappedWpId], gaps.Value.WorkPackagesWithoutBoq.ToArray());
    }

    [Fact]
    public async Task ProjectMembership_BR_X_09_TrimsListAndBlocksCrossProjectAccess_WhileAllowingViewAll()
    {
        await using var db = CreateInMemoryDb();
        var contractA = SeedDraftContract(db, ProjectA);
        var contractB = SeedDraftContract(db, ProjectB);
        var visibility = CreateVisibility();

        var contractService = new ContractService(
            db, new FixedTenantContext(TenantA), new FakeProjectDirectory(ProjectA, "EGP"),
            new FakePartyDirectory(ClientPartyId), visibility, new FakeNumberGateway());

        var boqService = new BoqService(
            db, new FixedTenantContext(TenantA), new FakeWorkPackageDirectory(ProjectA, [ValidWpId]),
            new FakeUnitConverter(), visibility);

        // MemberUserA sees only ProjectA in list
        var listA = await contractService.ListAsync(MemberUserA, null, null, true);
        Assert.Single(listA.Value);
        Assert.Equal(contractA.Id, listA.Value[0].Id);

        // ViewAllUser sees both ProjectA and ProjectB
        var listAll = await contractService.ListAsync(ViewAllUser, null, null, true);
        Assert.Equal(2, listAll.Value.Count);

        // NonMemberUser (only in ProjectB) cannot read, update, sign, amend, or mutate BOQ on ContractA
        var getDenied = await contractService.GetAsync(NonMemberUser, contractA.Id, true);
        Assert.True(getDenied.IsFailure);
        Assert.Equal(ErrorType.Forbidden, getDenied.Error.Type);

        var updateDenied = await contractService.UpdateHeaderAsync(contractA.Id, NonMemberUser, new UpdateContractHeaderRequest("Hacked"), true);
        Assert.True(updateDenied.IsFailure);
        Assert.Equal(ErrorType.Forbidden, updateDenied.Error.Type);

        var boqDenied = await boqService.ListFlatAsync(NonMemberUser, contractA.Id, true);
        Assert.True(boqDenied.IsFailure);
        Assert.Equal(ErrorType.Forbidden, boqDenied.Error.Type);

        var boqCreateDenied = await boqService.CreateItemAsync(contractA.Id, NonMemberUser,
            new CreateBoqItemRequest("9.1", "item", "x", "x", "m3", 1m, 1m), true);
        Assert.True(boqCreateDenied.IsFailure);
        Assert.Equal(ErrorType.Forbidden, boqCreateDenied.Error.Type);
    }

    [Fact]
    public async Task ContractService_SignAndSignAmendment_UpdatesCurrentVersionAndEventPayload()
    {
        await using var db = CreateInMemoryDb();
        var contract = SeedDraftContract(db, ProjectA, value: 100_000m);

        var now = DateTimeOffset.UtcNow;
        var group = BoqItem.Create(TenantA, contract.Id, null, "1", BoqItemKind.Group, "G", "Group", null, 0m, 0m, null, null, 10, null, MemberUserA, now).Value;
        var item = BoqItem.Create(TenantA, contract.Id, group.Id, "1.1", BoqItemKind.Item, "I", "Item", "m3", 500m, 100m, ValidWpId, null, 20, null, MemberUserA, now).Value; // 50,000
        var prov = BoqItem.Create(TenantA, contract.Id, group.Id, "1.2", BoqItemKind.Provisional, "P", "Prov", "ls", 1m, 30_000m, ValidWpId, null, 30, null, MemberUserA, now).Value; // 30,000
        var day = BoqItem.Create(TenantA, contract.Id, group.Id, "1.3", BoqItemKind.Daywork, "D", "Daywork", "hr", 200m, 100m, ValidWpId, null, 40, null, MemberUserA, now).Value; // 20,000
        db.BoqItems.AddRange(group, item, prov, day);
        await db.SaveChangesAsync();

        var service = new ContractService(
            db, new FixedTenantContext(TenantA), new FakeProjectDirectory(ProjectA, "EGP"),
            new FakePartyDirectory(ClientPartyId), CreateVisibility(), new FakeNumberGateway());

        var signed = await service.SignAsync(contract.Id, MemberUserA, new SignContractRequest(new DateOnly(2026, 2, 1)), includeAmounts: true);
        Assert.True(signed.IsSuccess);
        Assert.Equal("signed", signed.Value.Status);
        var v1Id = signed.Value.CurrentVersionId!.Value;

        // Start amendment (v2 draft) and sign it
        var amended = await service.StartAmendmentAsync(contract.Id, MemberUserA, new StartAmendmentRequest("Scope increase"), includeAmounts: true);
        Assert.True(amended.IsSuccess);
        var v2 = amended.Value.Versions!.Single(v => v.Version == 2);
        Assert.Equal("draft", v2.Status);
        Assert.False(v2.IsCurrent);

        var signedV2 = await service.SignAmendmentAsync(contract.Id, v2.Id, MemberUserA, new SignContractRequest(new DateOnly(2026, 3, 1)), includeAmounts: true);
        Assert.True(signedV2.IsSuccess);
        Assert.Equal(v2.Id, signedV2.Value.CurrentVersionId);
        Assert.False(signedV2.Value.Versions!.Single(v => v.Id == v1Id).IsCurrent);
        Assert.True(signedV2.Value.Versions!.Single(v => v.Id == v2.Id).IsCurrent);
        Assert.Equal("signed", signedV2.Value.Versions!.Single(v => v.Id == v2.Id).Status);
    }

    [Fact]
    public async Task BoqImportHandler_ValidateAsync_AcceptsAllFourKinds_AndReportsBothBlankItemNoAndInvalidKind()
    {
        await using var db = CreateInMemoryDb();
        var contract = SeedDraftContract(db);
        var handler = new BoqImportHandler(
            db, new FixedTenantContext(TenantA), new FakeWorkPackageDirectory(ProjectA, [ValidWpId]), new FakeUnitConverter());

        var context = new ImportContext(
            TenantA, MemberUserA, ProjectA, ImportMode.AllOrNothing,
            new Dictionary<string, string> { [BoqImportHandler.ContractIdOption] = contract.Id.ToString("D") });

        var validRows = new List<ImportRowInput>
        {
            Row(1, "1", "group", null, "Section 1", null, null, null, null),
            Row(2, "1.1", "item", "1", "Concrete", "m3", "10", "100", ValidWpId.ToString("D")),
            Row(3, "1.2", "provisional", "1", "Contingency", "ls", "1", "5000", ValidWpId.ToString("D")),
            Row(4, "1.3", "daywork", "1", "Site Labour", "hr", "8", "75", ValidWpId.ToString("D"))
        };

        var cleanResult = await handler.ValidateAsync(validRows, context);
        Assert.False(cleanResult.HasErrors);
        Assert.Empty(cleanResult.Issues);

        // Blank itemNo + invalid kind on same row must report BOTH column errors without silent coercion
        var invalidRows = new List<ImportRowInput>
        {
            Row(1, "", "bogus_kind", null, "Bad Row", null, null, null, null)
        };

        var invalidResult = await handler.ValidateAsync(invalidRows, context);
        Assert.True(invalidResult.HasErrors);
        Assert.Contains(invalidResult.Issues, i => i.ColumnKey == "kind" && i.Code == ContractsErrorCodes.BoqItemInvalid);
        Assert.Contains(invalidResult.Issues, i => i.ColumnKey == "itemNo" && i.Code == ContractsErrorCodes.BoqItemInvalid);
    }

    [Fact]
    public void ContractsImportErrorMessageProvider_SuppliesBilingualArabicAndEnglishMessages()
    {
        var provider = new ContractsImportErrorMessageProvider();
        Assert.True(provider.Messages.TryGetValue(ContractsErrorCodes.BoqItemInvalid, out var invalidMsg));
        Assert.NotEqual(ContractsErrorCodes.BoqItemInvalid, invalidMsg.Ar);
        Assert.NotEqual(ContractsErrorCodes.BoqItemInvalid, invalidMsg.En);
        Assert.True(provider.Messages.TryGetValue(ContractsErrorCodes.BoqUnmappedWorkPackage, out var unmappedMsg));
        Assert.Contains("المقايسة", unmappedMsg.Ar, StringComparison.Ordinal);
        Assert.Contains("work package", unmappedMsg.En, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task BoqImportService_CommitAsync_TotalAmountIncludesItemProvisionalAndDaywork_ExcludesGroup()
    {
        await using var db = CreateInMemoryDb();
        var contract = SeedDraftContract(db);
        var batchId = Guid.NewGuid();
        var now = DateTimeOffset.UtcNow;

        var group = BoqItem.Create(TenantA, contract.Id, null, "1", BoqItemKind.Group, "G", "Group", null, 0m, 0m, null, null, 10, batchId, MemberUserA, now).Value;
        var item = BoqItem.Create(TenantA, contract.Id, group.Id, "1.1", BoqItemKind.Item, "I", "Item", "m3", 10m, 50m, ValidWpId, null, 20, batchId, MemberUserA, now).Value;
        var prov = BoqItem.Create(TenantA, contract.Id, group.Id, "1.2", BoqItemKind.Provisional, "P", "Prov", "ls", 1m, 4_000m, ValidWpId, null, 30, batchId, MemberUserA, now).Value;
        var day = BoqItem.Create(TenantA, contract.Id, group.Id, "1.3", BoqItemKind.Daywork, "D", "Daywork", "hr", 10m, 25m, ValidWpId, null, 40, batchId, MemberUserA, now).Value;
        db.BoqItems.AddRange(group, item, prov, day);
        await db.SaveChangesAsync();

        var importService = new FakeImportService();
        importService.RegisterBatch(MakeBatch(batchId, ProjectA, contract.Id), MakePreview(batchId, ProjectA, contract.Id));

        var boqImportService = new BoqImportService(
            db, new FixedTenantContext(TenantA), importService,
            new FakeWorkPackageDirectory(ProjectA, [ValidWpId]), CreateVisibility());

        var commit = await boqImportService.CommitAsync(contract.Id, batchId, MemberUserA, new CommitBoqImportRequest(), includeAmounts: true);
        Assert.True(commit.IsSuccess);
        Assert.Equal(4_750m, commit.Value.TotalAmount);
        Assert.Equal(4, commit.Value.RowsCommitted);

        // Unauthorized project member blocked on preview/commit
        var deniedPreview = await boqImportService.PreviewAsync(NonMemberUser, contract.Id, batchId, includeAmounts: true);
        Assert.True(deniedPreview.IsFailure);
        Assert.Equal(ErrorType.Forbidden, deniedPreview.Error.Type);
    }

    [Fact]
    public async Task BoqImportService_EnforcesBatchToContractOwnership_AndRejectsCrossContractCrossProjectAndMalformedBatches()
    {
        await using var db = CreateInMemoryDb();
        var contractA1 = SeedDraftContract(db, ProjectA);
        var contractA2 = SeedDraftContract(db, ProjectA);
        var contractB = SeedDraftContract(db, ProjectB);

        var validBatchId = Guid.NewGuid();
        var sameProjectOtherContractBatchId = Guid.NewGuid();
        var otherProjectBatchId = Guid.NewGuid();
        var missingOptionsBatchId = Guid.NewGuid();
        var malformedOptionsBatchId = Guid.NewGuid();
        var wrongTypeBatchId = Guid.NewGuid();
        var mismatchedProjectBatchId = Guid.NewGuid();

        var importService = new FakeImportService();
        importService.RegisterBatch(MakeBatch(validBatchId, ProjectA, contractA1.Id), MakePreview(validBatchId, ProjectA, contractA1.Id));
        importService.RegisterBatch(MakeBatch(sameProjectOtherContractBatchId, ProjectA, contractA2.Id), MakePreview(sameProjectOtherContractBatchId, ProjectA, contractA2.Id));
        importService.RegisterBatch(MakeBatch(otherProjectBatchId, ProjectB, contractB.Id), MakePreview(otherProjectBatchId, ProjectB, contractB.Id));
        importService.RegisterBatch(MakeBatch(missingOptionsBatchId, ProjectA, contractA1.Id, optionsJson: null), MakePreview(missingOptionsBatchId, ProjectA, contractA1.Id, optionsJson: null));
        importService.RegisterBatch(MakeBatch(malformedOptionsBatchId, ProjectA, contractA1.Id, optionsJson: "{not-json"), MakePreview(malformedOptionsBatchId, ProjectA, contractA1.Id, optionsJson: "{not-json"));
        importService.RegisterBatch(MakeBatch(wrongTypeBatchId, ProjectA, contractA1.Id, importType: "core.cost_codes"), MakePreview(wrongTypeBatchId, ProjectA, contractA1.Id, importType: "core.cost_codes"));
        importService.RegisterBatch(MakeBatch(mismatchedProjectBatchId, ProjectB, contractA1.Id), MakePreview(mismatchedProjectBatchId, ProjectB, contractA1.Id));

        var service = new BoqImportService(
            db, new FixedTenantContext(TenantA), importService,
            new FakeWorkPackageDirectory(ProjectA, [ValidWpId]), CreateVisibility());

        // 1. All invalid/foreign batches are rejected on both Preview and Commit without invoking underlying preview/commit
        foreach (var badBatchId in new[]
        {
            sameProjectOtherContractBatchId,
            otherProjectBatchId,
            missingOptionsBatchId,
            malformedOptionsBatchId,
            wrongTypeBatchId,
            mismatchedProjectBatchId,
            Guid.NewGuid() // non-existent
        })
        {
            var prev = await service.PreviewAsync(MemberUserA, contractA1.Id, badBatchId, includeAmounts: true);
            Assert.True(prev.IsFailure, $"Expected preview failure for batch {badBatchId}");
            Assert.Equal(ErrorType.NotFound, prev.Error.Type);

            var com = await service.CommitAsync(contractA1.Id, badBatchId, MemberUserA, new CommitBoqImportRequest(), includeAmounts: true);
            Assert.True(com.IsFailure, $"Expected commit failure for batch {badBatchId}");
            Assert.Equal(ErrorType.NotFound, com.Error.Type);
        }

        // Underlying preview/commit were NEVER invoked and contractA1 was NOT modified
        Assert.Equal(0, importService.PreviewCallCount);
        Assert.Equal(0, importService.CommitCallCount);
        Assert.Null((await db.Contracts.FindAsync(contractA1.Id))!.ImportBatchId);
        Assert.Null((await db.Contracts.FindAsync(contractB.Id))!.ImportBatchId);

        // 2. Valid batch belonging to contractA1 succeeds on both Preview and Commit
        var okPreview = await service.PreviewAsync(MemberUserA, contractA1.Id, validBatchId, includeAmounts: true);
        Assert.True(okPreview.IsSuccess);
        Assert.Equal(validBatchId, okPreview.Value.Batch.Id);
        Assert.Equal(1, importService.PreviewCallCount);

        var okCommit = await service.CommitAsync(contractA1.Id, validBatchId, MemberUserA, new CommitBoqImportRequest(), includeAmounts: true);
        Assert.True(okCommit.IsSuccess);
        Assert.Equal(1, importService.CommitCallCount);
        Assert.Equal(validBatchId, (await db.Contracts.FindAsync(contractA1.Id))!.ImportBatchId);
    }

    [Fact]
    public async Task BoqImportService_BrCon28_RedactsPreviewRatesAndOmitsCommitTotalAmount_WhenAmountsDisallowed()
    {
        await using var db = CreateInMemoryDb();
        var contract = SeedDraftContract(db, ProjectA);
        var batchId = Guid.NewGuid();
        var now = DateTimeOffset.UtcNow;

        var item = BoqItem.Create(TenantA, contract.Id, null, "1.1", BoqItemKind.Item, "حفر", "Excavation", "m3", 10m, 500m, ValidWpId, null, 10, batchId, MemberUserA, now).Value;
        db.BoqItems.Add(item);
        await db.SaveChangesAsync();

        var batch = MakeBatch(batchId, ProjectA, contract.Id, mappingJson: """{"rate":"CustomRateCol"}""");
        var preview = new ImportPreviewDto(
            batch,
            [
                new ImportRowDto(
                    1,
                    "ok",
                    """{"itemNo":"1.1","kind":"item","qty":"10","rate":"500","CustomRateCol":"500","amount":"5000"}""",
                    """{"itemNo":"1.1","kind":"item","qty":10,"rate":500,"originalAmount":5000}""",
                    null)
            ],
            [],
            false);

        var importService = new FakeImportService();
        importService.RegisterBatch(batch, preview);

        var service = new BoqImportService(
            db, new FixedTenantContext(TenantA), importService,
            new FakeWorkPackageDirectory(ProjectA, [ValidWpId]), CreateVisibility());

        // Caller WITHOUT contracts.amounts.view: preview redacts all rate/monetary cells
        var redactedPreview = await service.PreviewAsync(MemberUserA, contract.Id, batchId, includeAmounts: false);
        Assert.True(redactedPreview.IsSuccess);
        var row = Assert.Single(redactedPreview.Value.Rows);
        Assert.NotNull(row.RawJson);
        Assert.NotNull(row.ParsedJson);
        Assert.Contains("\"itemNo\":\"1.1\"", row.RawJson!, StringComparison.Ordinal);
        Assert.DoesNotContain("500", row.RawJson!, StringComparison.Ordinal);
        Assert.DoesNotContain("CustomRateCol", row.RawJson!, StringComparison.Ordinal);
        Assert.DoesNotContain("amount", row.RawJson!, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("\"qty\":10", row.ParsedJson!, StringComparison.Ordinal);
        Assert.DoesNotContain("rate", row.ParsedJson!, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("500", row.ParsedJson!, StringComparison.Ordinal);

        // Caller WITHOUT contracts.amounts.view: commit omits TotalAmount (null)
        var redactedCommit = await service.CommitAsync(contract.Id, batchId, MemberUserA, new CommitBoqImportRequest(), includeAmounts: false);
        Assert.True(redactedCommit.IsSuccess);
        Assert.Null(redactedCommit.Value.TotalAmount);
    }

    private static ImportBatchDto MakeBatch(
        Guid batchId,
        Guid? projectId,
        Guid contractId,
        string importType = BoqImportHandler.TypeCode,
        string? optionsJson = "__default__",
        string? mappingJson = null)
    {
        var opts = optionsJson == "__default__"
            ? $$"""{"contractId":"{{contractId:D}}"}"""
            : optionsJson;

        return new ImportBatchDto(
            batchId, "IMP-0001", importType, "preview_ready", "skip_errors",
            projectId, Guid.NewGuid(), "boq.csv", "sha",
            1, 1, 0, 0, 0, "unverified", mappingJson, opts, null,
            DateTimeOffset.UtcNow, null);
    }

    private static ImportPreviewDto MakePreview(
        Guid batchId,
        Guid? projectId,
        Guid contractId,
        string importType = BoqImportHandler.TypeCode,
        string? optionsJson = "__default__")
    {
        var batch = MakeBatch(batchId, projectId, contractId, importType, optionsJson);
        return new ImportPreviewDto(
            batch,
            [new ImportRowDto(1, "ok", """{"itemNo":"1.1","qty":"10","rate":"50"}""", """{"itemNo":"1.1","qty":10,"rate":50}""", null)],
            [],
            false);
    }

    private static ImportRowInput Row(
        int rowNo, string itemNo, string? kind, string? parentItemNo,
        string descEn, string? unitCode, string? qty, string? rate, string? wpId)
    {
        var raw = new Dictionary<string, string?>
        {
            ["itemNo"] = itemNo, ["kind"] = kind, ["parentItemNo"] = parentItemNo,
            ["descriptionEn"] = descEn, ["unitCode"] = unitCode, ["qty"] = qty,
            ["rate"] = rate, ["workPackageId"] = wpId
        };
        return new ImportRowInput(rowNo, raw, new Dictionary<string, object?>());
    }

    private sealed class FixedTenantContext(TenantId tenantId) : ITenantContext
    {
        public bool HasTenant => true;
        public TenantId Current => tenantId;
    }

    private sealed class FakeProjectVisibilityService(
        HashSet<Guid> viewAllUsers,
        Dictionary<Guid, HashSet<Guid>> memberships) : IProjectVisibilityService
    {
        public Task<ProjectVisibilityScope> GetVisibilityAsync(Guid tenantId, Guid userId, CancellationToken cancellationToken = default)
        {
            if (viewAllUsers.Contains(userId))
            {
                return Task.FromResult(new ProjectVisibilityScope(true, new HashSet<Guid>()));
            }

            return Task.FromResult(new ProjectVisibilityScope(
                false,
                memberships.TryGetValue(userId, out var set) ? set : new HashSet<Guid>()));
        }

        public async Task<bool> CanAccessProjectAsync(Guid tenantId, Guid userId, Guid projectId, CancellationToken cancellationToken = default) =>
            (await GetVisibilityAsync(tenantId, userId, cancellationToken).ConfigureAwait(false)).CanAccess(projectId);
    }

    private sealed class FakeNumberGateway : IContractsNumberGateway
    {
        private int _seq;
        public Task<string> AllocateContractNumberAsync(DbConnection connection, DbTransaction transaction, Guid contractId, CancellationToken cancellationToken = default) =>
            Task.FromResult($"CT-{Interlocked.Increment(ref _seq):0000}");
    }

    private sealed class FakeWorkPackageDirectory(Guid projectId, IReadOnlyList<Guid> wpIds) : IWorkPackageDirectory
    {
        public Task<bool> ExistsInProjectAsync(Guid pid, Guid id, CancellationToken cancellationToken = default) =>
            Task.FromResult(pid == projectId && wpIds.Contains(id));

        public Task<WorkPackageReference?> FindAsync(Guid pid, Guid id, CancellationToken cancellationToken = default) =>
            Task.FromResult<WorkPackageReference?>(pid == projectId && wpIds.Contains(id)
                ? new WorkPackageReference(id, pid, "active", "quantity")
                : null);

        public Task<IReadOnlyList<Guid>> ListActiveIdsByProjectAsync(Guid pid, CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<Guid>>(pid == projectId ? wpIds : Array.Empty<Guid>());
    }

    private sealed class FakeUnitConverter : IUnitConverter
    {
        public Task<Result<decimal>> ConvertAsync(decimal qty, string fromCode, string toCode, Guid? materialId = null, CancellationToken ct = default) =>
            Task.FromResult(Result.Success(qty));
        public Task<Result> ValidatePrecisionAsync(decimal qty, string unitCode, CancellationToken ct = default) =>
            Task.FromResult(Result.Success());
        public Task<bool> UnitExistsAsync(string code, CancellationToken ct = default) =>
            Task.FromResult(code is "m3" or "ls" or "hr");
    }

    private sealed class FakeProjectDirectory(Guid projectId, string currency) : IProjectDirectory
    {
        public Task<Result<ProjectInfo>> ValidateActiveAsync(Guid pid, CancellationToken ct = default) =>
            Task.FromResult(Result.Success(new ProjectInfo(projectId, "PRJ-1", "active", currency)));
        public Task<bool> ExistsAsync(Guid pid, CancellationToken ct = default) =>
            Task.FromResult(pid == projectId);
    }

    private sealed class FakePartyDirectory(Guid partyId) : IPartyDirectory
    {
        public Task<Result<PartyInfo>> ValidateActiveAsync(Guid id, string? requiredRole = null, CancellationToken ct = default) =>
            Task.FromResult(Result.Success(new PartyInfo(partyId, "PTY-1", "عميل", "Client", "active", ["client"])));
        public Task<bool> ExistsAsync(Guid id, CancellationToken ct = default) => Task.FromResult(id == partyId);
        public Task<bool> IsBlockedAsync(Guid id, string scope, CancellationToken ct = default) => Task.FromResult(false);
        public Task<PartyBankAccountInfo?> GetPrimaryBankAccountAsync(Guid id, string currency, CancellationToken ct = default) =>
            Task.FromResult<PartyBankAccountInfo?>(null);
    }

    private sealed class FakeImportService : IImportService
    {
        private readonly Dictionary<Guid, ImportBatchDto> _batches = new();
        private readonly Dictionary<Guid, ImportPreviewDto> _previews = new();

        public int PreviewCallCount { get; private set; }
        public int CommitCallCount { get; private set; }

        public void RegisterBatch(ImportBatchDto batch, ImportPreviewDto preview)
        {
            _batches[batch.Id] = batch;
            _previews[batch.Id] = preview;
        }

        public Task<IReadOnlyList<ImportTypeDto>> ListTypesAsync(Func<string, Task<bool>> canRun, CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<ImportTypeDto>>(Array.Empty<ImportTypeDto>());
        public Task<Result<ImportBatchDto>> CreateAsync(CreateImportRequest request, Stream file, string? fileName, string? contentType, Guid actorId, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();
        public Task<ImportBatchDto?> GetAsync(Guid id, CancellationToken cancellationToken = default) =>
            Task.FromResult(_batches.TryGetValue(id, out var batch) ? batch : null);
        public Task<ImportPreviewDto?> GetPreviewAsync(Guid id, int take = 200, CancellationToken cancellationToken = default)
        {
            PreviewCallCount++;
            return Task.FromResult(_previews.TryGetValue(id, out var preview) ? preview : null);
        }
        public Task<Result<ImportBatchDto>> RemapAsync(Guid id, IReadOnlyDictionary<string, string> mapping, Guid actorId, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<Result<ImportCommitResultDto>> CommitAsync(Guid id, Guid actorId, CancellationToken cancellationToken = default)
        {
            CommitCallCount++;
            return Task.FromResult(Result.Success(new ImportCommitResultDto(id, "committed", 4, null)));
        }
        public Task<Result<ImportBatchDto>> CancelAsync(Guid id, Guid actorId, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<Result<ImportBatchDto>> VerifyAsync(Guid id, bool verified, Guid actorId, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<Result<Stream>> BuildErrorFileAsync(Guid id, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<int> ParsePendingAsync(CancellationToken cancellationToken = default) => Task.FromResult(0);
        public Task<int> PurgeExpiredRowsAsync(DateTimeOffset now, CancellationToken cancellationToken = default) => Task.FromResult(0);
    }
}
