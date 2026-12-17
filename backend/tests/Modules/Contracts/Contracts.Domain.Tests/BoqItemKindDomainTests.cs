using Construction.Contracts.Contracts;
using Construction.Contracts.Contracts.Dtos;
using Construction.Contracts.Core.Application;
using Construction.Contracts.Core.Domain;
using Construction.Kernel.Tenancy;
using Xunit;

namespace Construction.Contracts.Domain.Tests;

public sealed class BoqItemKindDomainTests
{
    private static readonly TenantId TenantA = new(Guid.Parse("11111111-1111-1111-1111-111111111111"));
    private static readonly Guid ProjectId = Guid.Parse("22222222-2222-2222-2222-222222222222");
    private static readonly Guid ClientPartyId = Guid.Parse("33333333-3333-3333-3333-333333333333");
    private static readonly Guid ActorId = Guid.Parse("44444444-4444-4444-4444-444444444444");
    private static readonly DateTimeOffset Now = new(2026, 12, 16, 12, 0, 0, TimeSpan.Zero);

    [Theory]
    [InlineData("group", BoqItemKind.Group)]
    [InlineData("item", BoqItemKind.Item)]
    [InlineData("provisional", BoqItemKind.Provisional)]
    [InlineData("daywork", BoqItemKind.Daywork)]
    public void TryParseBoqItemKind_ParsesAllFourExactLowercaseValues(string raw, BoqItemKind expected)
    {
        var ok = ContractEnumExtensions.TryParseBoqItemKind(raw, out var parsed);
        Assert.True(ok);
        Assert.Equal(expected, parsed);
        Assert.Equal(raw, parsed.ToDbString());
        Assert.Equal(expected, ContractEnumExtensions.ParseBoqItemKind(raw));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("lump_sum")]
    [InlineData("unknown")]
    [InlineData("provisional_sum")]
    public void TryParseBoqItemKind_RejectsInvalidAndUnsupportedValues(string? raw)
    {
        Assert.False(ContractEnumExtensions.TryParseBoqItemKind(raw, out _));
        Assert.Throws<InvalidOperationException>(() => ContractEnumExtensions.ParseBoqItemKind(raw));
    }

    [Fact]
    public void BoqItem_Create_RejectsUndefinedEnumValue()
    {
        var result = BoqItem.Create(
            TenantA, Guid.NewGuid(), null, "1.1", (BoqItemKind)999,
            "بند", "Invalid", "m3", 1m, 10m, null, null, 10, null, ActorId, Now);

        Assert.True(result.IsFailure);
        Assert.Equal(ContractsErrorCodes.BoqItemInvalid, result.Error.Code);
    }

    [Theory]
    [InlineData(BoqItemKind.Item)]
    [InlineData(BoqItemKind.Provisional)]
    [InlineData(BoqItemKind.Daywork)]
    public void BoqItem_PricedLeafKinds_ComputeRound4Amount(BoqItemKind kind)
    {
        var result = BoqItem.Create(
            TenantA, Guid.NewGuid(), null, "1.1", kind,
            "بند", "Leaf", "ls", 1.23456m, 2.34567m,
            null, null, 10, null, ActorId, Now);

        Assert.True(result.IsSuccess);
        Assert.Equal(kind, result.Value.Kind);
        Assert.Equal(1.2346m, result.Value.OriginalQty);
        Assert.Equal(2.3457m, result.Value.OriginalRate);
        // round4(1.2346 * 2.3457) = round4(2.89600122) = 2.8960
        Assert.Equal(2.8960m, result.Value.OriginalAmount);
        Assert.Equal(2.8960m, result.Value.CurrentAmount);
        Assert.Equal("ls", result.Value.UnitCode);
    }

    [Fact]
    public void BoqItem_Group_AlwaysHasZeroAmountsAndStripsUnitAndWorkPackage()
    {
        var wpId = Guid.NewGuid();
        var result = BoqItem.Create(
            TenantA, Guid.NewGuid(), null, "1", BoqItemKind.Group,
            "قسم", "Section", "m3", 50m, 100m,
            wpId, Guid.NewGuid(), 10, null, ActorId, Now);

        Assert.True(result.IsSuccess);
        Assert.Equal(0m, result.Value.OriginalQty);
        Assert.Equal(0m, result.Value.CurrentQty);
        Assert.Equal(0m, result.Value.OriginalRate);
        Assert.Equal(0m, result.Value.CurrentRate);
        Assert.Equal(0m, result.Value.OriginalAmount);
        Assert.Equal(0m, result.Value.CurrentAmount);
        Assert.Null(result.Value.UnitCode);
        Assert.Null(result.Value.WorkPackageId);
        Assert.Null(result.Value.CostCodeId);

        // Assigning WP to group is a no-op
        result.Value.AssignWorkPackage(wpId, ActorId, Now);
        Assert.Null(result.Value.WorkPackageId);
    }

    [Theory]
    [InlineData(BoqItemKind.Item, -1, 10)]
    [InlineData(BoqItemKind.Item, 10, -1)]
    [InlineData(BoqItemKind.Provisional, -0.01, 100)]
    [InlineData(BoqItemKind.Provisional, 1, -100)]
    [InlineData(BoqItemKind.Daywork, -5, 50)]
    [InlineData(BoqItemKind.Daywork, 5, -50)]
    public void BoqItem_PricedLeafKinds_RejectNegativeQtyOrRate(BoqItemKind kind, decimal qty, decimal rate)
    {
        var result = BoqItem.Create(
            TenantA, Guid.NewGuid(), null, "1.1", kind,
            "بند", "Leaf", "hr", qty, rate, null, null, 10, null, ActorId, Now);

        Assert.True(result.IsFailure);
        Assert.Equal(ContractsErrorCodes.BoqItemInvalid, result.Error.Code);
    }

    [Theory]
    [InlineData(BoqItemKind.Item)]
    [InlineData(BoqItemKind.Provisional)]
    [InlineData(BoqItemKind.Daywork)]
    public void BoqItem_PricedLeafKinds_RequireUnitCode(BoqItemKind kind)
    {
        var result = BoqItem.Create(
            TenantA, Guid.NewGuid(), null, "1.1", kind,
            "بند", "Leaf", null, 10m, 20m, null, null, 10, null, ActorId, Now);

        Assert.True(result.IsFailure);
        Assert.Equal(ContractsErrorCodes.BoqItemInvalid, result.Error.Code);
    }

    [Theory]
    [InlineData(BoqItemKind.Item)]
    [InlineData(BoqItemKind.Provisional)]
    [InlineData(BoqItemKind.Daywork)]
    public void BoqItem_Update_EnforcesSameValidationAndRoundingAsCreate(BoqItemKind kind)
    {
        var item = BoqItem.Create(
            TenantA, Guid.NewGuid(), null, "1.1", kind,
            "بند", "Leaf", "m3", 10m, 20m, null, null, 10, null, ActorId, Now).Value;

        // Missing unit rejected
        var missingUnit = item.Update(ContractStatus.Draft, null, "بند", "Leaf", "", 5m, 10m, null, null, 10, ActorId, Now);
        Assert.True(missingUnit.IsFailure);
        Assert.Equal(ContractsErrorCodes.BoqItemInvalid, missingUnit.Error.Code);

        // Negative rate rejected
        var negRate = item.Update(ContractStatus.Draft, null, "بند", "Leaf", "m3", 5m, -1m, null, null, 10, ActorId, Now);
        Assert.True(negRate.IsFailure);
        Assert.Equal(ContractsErrorCodes.BoqItemInvalid, negRate.Error.Code);

        // Self-parent rejected
        var selfParent = item.Update(ContractStatus.Draft, item.Id, "بند", "Leaf", "m3", 5m, 10m, null, null, 10, ActorId, Now);
        Assert.True(selfParent.IsFailure);
        Assert.Equal(ContractsErrorCodes.BoqInvalidHierarchy, selfParent.Error.Code);

        // Valid update recalculates round4 amount and allows WP assignment
        var wpId = Guid.NewGuid();
        var updated = item.Update(ContractStatus.Draft, null, "بند محدث", "Updated", "hr", 3.33333m, 4.44444m, wpId, null, 20, ActorId, Now);
        Assert.True(updated.IsSuccess);
        Assert.Equal(3.3333m, item.OriginalQty);
        Assert.Equal(4.4444m, item.OriginalRate);
        // round4(3.3333 * 4.4444) = round4(14.81451852) = 14.8145
        Assert.Equal(14.8145m, item.OriginalAmount);
        Assert.Equal(14.8145m, item.CurrentAmount);
        Assert.Equal(wpId, item.WorkPackageId);
    }

    [Fact]
    public void BoqItem_Update_Group_PreservesZeroAmountsAndHierarchyCheck()
    {
        var group = BoqItem.Create(
            TenantA, Guid.NewGuid(), null, "1", BoqItemKind.Group,
            "قسم", "Section", null, 0m, 0m, null, null, 10, null, ActorId, Now).Value;

        var selfParent = group.Update(ContractStatus.Draft, group.Id, "قسم", "Section", null, 0m, 0m, null, null, 10, ActorId, Now);
        Assert.True(selfParent.IsFailure);
        Assert.Equal(ContractsErrorCodes.BoqInvalidHierarchy, selfParent.Error.Code);

        var updated = group.Update(ContractStatus.Draft, null, "قسم محدث", "Updated Section", "m3", 99m, 99m, Guid.NewGuid(), null, 20, ActorId, Now);
        Assert.True(updated.IsSuccess);
        Assert.Equal(0m, group.OriginalAmount);
        Assert.Equal(0m, group.CurrentAmount);
        Assert.Null(group.UnitCode);
        Assert.Null(group.WorkPackageId);
    }

    [Fact]
    public void Signing_MixedPricedLeafKinds_IncludesItemProvisionalDaywork_ExcludesGroup_AndChecksTolerance()
    {
        var contract = ClientContract.CreateDraft(
            TenantA, ProjectId, "CT-2026-0001", ClientPartyId, "Mixed BOQ Contract",
            ContractType.Measure, "EGP",
            new CreateContractVersionTermsRequest(100_000m, new DateOnly(2026, 1, 1), new DateOnly(2026, 12, 31)),
            null, ActorId, Now).Value;

        var group = BoqItem.Create(TenantA, contract.Id, null, "1", BoqItemKind.Group, "G", "Group", "m3", 999m, 999m, null, null, 10, null, ActorId, Now).Value;
        var item = BoqItem.Create(TenantA, contract.Id, group.Id, "1.1", BoqItemKind.Item, "I", "Item", "m3", 500m, 100m, null, null, 20, null, ActorId, Now).Value; // 50,000
        var provisional = BoqItem.Create(TenantA, contract.Id, group.Id, "1.2", BoqItemKind.Provisional, "P", "Provisional", "ls", 1m, 30_000m, null, null, 30, null, ActorId, Now).Value; // 30,000
        var daywork = BoqItem.Create(TenantA, contract.Id, group.Id, "1.3", BoqItemKind.Daywork, "D", "Daywork", "hr", 200m, 102m, null, null, 40, null, ActorId, Now).Value; // 20,400

        var allItems = new[] { group, item, provisional, daywork };
        var leafTotal = allItems.Where(i => i.Kind.IsPricedLeaf()).Sum(i => i.OriginalAmount);
        // 50,000 + 30,000 + 20,400 = 100,400 (0.4% diff <= 0.5% tolerance; group is 0)
        Assert.Equal(100_400m, leafTotal);

        var signWithinTolerance = contract.Sign(
            new DateOnly(2026, 2, 1), leafTotal, hasActiveBoqLineItems: true,
            boqMismatchAcknowledged: false, boqMismatchReason: null, ActorId, Now);
        Assert.True(signWithinTolerance.IsSuccess);

        // Exceeding 0.5% tolerance with mixed kinds requires ack + reason
        var contract2 = ClientContract.CreateDraft(
            TenantA, ProjectId, "CT-2026-0002", ClientPartyId, "Mixed BOQ Mismatch",
            ContractType.LumpSum, "EGP",
            new CreateContractVersionTermsRequest(100_000m, new DateOnly(2026, 1, 1), new DateOnly(2026, 12, 31)),
            null, ActorId, Now).Value;

        var mismatchTotal = 50_000m + 30_000m + 25_000m; // 105,000 (5% diff > 0.5%)
        var failNoAck = contract2.Sign(new DateOnly(2026, 2, 1), mismatchTotal, true, false, null, ActorId, Now);
        Assert.True(failNoAck.IsFailure);
        Assert.Equal(ContractsErrorCodes.BoqMismatch, failNoAck.Error.Code);

        var failNoReason = contract2.Sign(new DateOnly(2026, 2, 1), mismatchTotal, true, true, "  ", ActorId, Now);
        Assert.True(failNoReason.IsFailure);
        Assert.Equal(ContractsErrorCodes.BoqMismatch, failNoReason.Error.Code);

        var okWithAck = contract2.Sign(new DateOnly(2026, 2, 1), mismatchTotal, true, true, "Includes provisional allowance", ActorId, Now);
        Assert.True(okWithAck.IsSuccess);
    }

    [Fact]
    public void ContractsMapper_ExposesAllFourKindsInTreeAndDto()
    {
        var contractId = Guid.NewGuid();
        var group = BoqItem.Create(TenantA, contractId, null, "1", BoqItemKind.Group, "G", "Group", null, 0, 0, null, null, 10, null, ActorId, Now).Value;
        var item = BoqItem.Create(TenantA, contractId, group.Id, "1.1", BoqItemKind.Item, "I", "Item", "m3", 10, 5, null, null, 20, null, ActorId, Now).Value;
        var prov = BoqItem.Create(TenantA, contractId, group.Id, "1.2", BoqItemKind.Provisional, "P", "Prov", "ls", 1, 1000, null, null, 30, null, ActorId, Now).Value;
        var day = BoqItem.Create(TenantA, contractId, group.Id, "1.3", BoqItemKind.Daywork, "D", "Daywork", "hr", 8, 50, null, null, 40, null, ActorId, Now).Value;

        var tree = ContractsMapper.BuildTree([day, prov, item, group], includeAmounts: true);
        var root = Assert.Single(tree);
        Assert.Equal("group", root.Item.Kind);
        Assert.Equal(["item", "provisional", "daywork"], root.Children.Select(c => c.Item.Kind).ToArray());
    }
}
