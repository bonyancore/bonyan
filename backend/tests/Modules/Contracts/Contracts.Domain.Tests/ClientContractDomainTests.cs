using Construction.Contracts.Contracts;
using Construction.Contracts.Contracts.Dtos;
using Construction.Contracts.Core.Application;
using Construction.Contracts.Core.Domain;
using Construction.Kernel.Tenancy;
using Xunit;

namespace Construction.Contracts.Domain.Tests;

public sealed class ClientContractDomainTests
{
    private static readonly TenantId TenantA = new(Guid.Parse("11111111-1111-1111-1111-111111111111"));
    private static readonly Guid ProjectId = Guid.Parse("22222222-2222-2222-2222-222222222222");
    private static readonly Guid ClientPartyId = Guid.Parse("33333333-3333-3333-3333-333333333333");
    private static readonly Guid ActorId = Guid.Parse("44444444-4444-4444-4444-444444444444");
    private static readonly DateTimeOffset Now = new(2026, 12, 16, 12, 0, 0, TimeSpan.Zero);

    private static CreateContractVersionTermsRequest DefaultTerms(decimal value = 100_000m) =>
        new(
            ContractValue: value,
            StartDate: new DateOnly(2026, 1, 1),
            CompletionDate: new DateOnly(2026, 12, 31),
            DefectsLiabilityMonths: 12,
            PaymentTermsDays: 30);

    [Theory]
    [InlineData(ContractType.CostPlus)]
    [InlineData(ContractType.DesignBuild)]
    public void CreateDraft_RejectsUnsupportedR1Types(ContractType type)
    {
        var result = ClientContract.CreateDraft(
            TenantA, ProjectId, "CT-2026-0001", ClientPartyId, "Main Contract",
            type, "EGP", DefaultTerms(), null, ActorId, Now);

        Assert.True(result.IsFailure);
        Assert.Equal(ContractsErrorCodes.ContractTypeUnsupported, result.Error.Code);
    }

    [Theory]
    [InlineData(ContractType.Measure)]
    [InlineData(ContractType.LumpSum)]
    public void CreateDraft_SupportedTypes_CreatesDraftAndInitialVersion(ContractType type)
    {
        var result = ClientContract.CreateDraft(
            TenantA, ProjectId, "CT-2026-0001", ClientPartyId, "Main Contract",
            type, "egp", DefaultTerms(250_000m), "EXT-1", ActorId, Now);

        Assert.True(result.IsSuccess);
        var contract = result.Value;
        Assert.Equal(ContractStatus.Draft, contract.Status);
        Assert.Equal("EGP", contract.Currency);
        Assert.Equal(250_000m, contract.OriginalContractValue);
        Assert.Single(contract.Versions);
        Assert.Equal(1, contract.Versions.First().Version);
        Assert.False(contract.Versions.First().IsCurrent);
    }

    [Fact]
    public void BoqItem_ComputesAmountWith4DecimalRounding_AndGroupHasZeroAmounts()
    {
        var groupResult = BoqItem.Create(
            TenantA, Guid.NewGuid(), null, "1", BoqItemKind.Group,
            "أعمال مدنية", "Civil Works", "m3", 10m, 50m,
            null, null, 10, null, ActorId, Now);

        Assert.True(groupResult.IsSuccess);
        Assert.Null(groupResult.Value.UnitCode);
        Assert.Equal(0m, groupResult.Value.OriginalQty);
        Assert.Equal(0m, groupResult.Value.OriginalRate);
        Assert.Equal(0m, groupResult.Value.OriginalAmount);

        var itemResult = BoqItem.Create(
            TenantA, Guid.NewGuid(), groupResult.Value.Id, "1.1", BoqItemKind.Item,
            "حفر", "Excavation", "m3", 1.23456m, 2.34567m,
            null, null, 20, null, ActorId, Now);

        Assert.True(itemResult.IsSuccess);
        // round4(1.2346 * 2.3457) = round4(2.89600122) = 2.8960
        Assert.Equal(1.2346m, itemResult.Value.OriginalQty);
        Assert.Equal(2.3457m, itemResult.Value.OriginalRate);
        Assert.Equal(2.8960m, itemResult.Value.OriginalAmount);
    }

    [Fact]
    public void Sign_WithinHalfPercentTolerance_SucceedsAndMarksCurrentVersion()
    {
        var contract = ClientContract.CreateDraft(
            TenantA, ProjectId, "CT-2026-0001", ClientPartyId, "Tower A",
            ContractType.Measure, "EGP", DefaultTerms(100_000m), null, ActorId, Now).Value;

        // 0.4% difference is within 0.5% tolerance
        var signResult = contract.Sign(
            new DateOnly(2026, 2, 1),
            boqTotal: 99_600m,
            hasActiveBoqLineItems: true,
            boqMismatchAcknowledged: false,
            boqMismatchReason: null,
            ActorId,
            Now);

        Assert.True(signResult.IsSuccess);
        Assert.Equal(ContractStatus.Signed, contract.Status);
        Assert.NotNull(contract.CurrentVersionId);
        Assert.True(contract.Versions.Single().IsCurrent);
        Assert.Equal("signed", contract.Versions.Single().Status);
        Assert.Equal(contract.Id, signResult.Value.ContractId);
    }

    [Fact]
    public void Sign_ExceedingToleranceWithoutAck_Fails_AndWithAckAndReason_Succeeds()
    {
        var contract = ClientContract.CreateDraft(
            TenantA, ProjectId, "CT-2026-0001", ClientPartyId, "Tower A",
            ContractType.LumpSum, "EGP", DefaultTerms(100_000m), null, ActorId, Now).Value;

        var failed = contract.Sign(
            new DateOnly(2026, 2, 1),
            boqTotal: 95_000m,
            hasActiveBoqLineItems: true,
            boqMismatchAcknowledged: false,
            boqMismatchReason: null,
            ActorId,
            Now);

        Assert.True(failed.IsFailure);
        Assert.Equal(ContractsErrorCodes.BoqMismatch, failed.Error.Code);

        var acked = contract.Sign(
            new DateOnly(2026, 2, 1),
            boqTotal: 95_000m,
            hasActiveBoqLineItems: true,
            boqMismatchAcknowledged: true,
            boqMismatchReason: "Provisional contingency excluded from BOQ.",
            ActorId,
            Now);

        Assert.True(acked.IsSuccess);
        Assert.Equal(ContractStatus.Signed, contract.Status);
    }

    [Fact]
    public void LifecycleTransitions_EnforceValidStateMachine()
    {
        var contract = ClientContract.CreateDraft(
            TenantA, ProjectId, "CT-2026-0001", ClientPartyId, "Tower A",
            ContractType.Measure, "EGP", DefaultTerms(100_000m), null, ActorId, Now).Value;

        Assert.Equal(ContractsErrorCodes.InvalidTransition, contract.Activate(ActorId, Now).Error.Code);

        Assert.True(contract.Sign(new DateOnly(2026, 2, 1), 100_000m, true, false, null, ActorId, Now).IsSuccess);
        Assert.True(contract.Activate(ActorId, Now).IsSuccess);
        Assert.Equal(ContractStatus.Active, contract.Status);

        Assert.True(contract.Suspend(ActorId, Now).IsSuccess);
        Assert.Equal(ContractStatus.Suspended, contract.Status);

        Assert.True(contract.Activate(ActorId, Now).IsSuccess);
        Assert.True(contract.Complete(ActorId, Now).IsSuccess);
        Assert.Equal(ContractStatus.Completed, contract.Status);

        Assert.True(contract.Close(new DateOnly(2026, 12, 31), ActorId, Now).IsSuccess);
        Assert.Equal(ContractStatus.Closed, contract.Status);
    }

    [Fact]
    public void BoqItem_SoftDelete_OnlyAllowedWhileDraft()
    {
        var item = BoqItem.Create(
            TenantA, Guid.NewGuid(), null, "1.1", BoqItemKind.Item,
            "بند", "Item", "m3", 10m, 20m, null, null, 10, null, ActorId, Now).Value;

        var locked = item.SoftDelete(ContractStatus.Signed, ActorId, Now);
        Assert.True(locked.IsFailure);
        Assert.Equal(ContractsErrorCodes.BoqLocked, locked.Error.Code);
        Assert.False(item.IsDeleted);

        var deleted = item.SoftDelete(ContractStatus.Draft, ActorId, Now);
        Assert.True(deleted.IsSuccess);
        Assert.True(item.IsDeleted);
    }

    [Fact]
    public void ContractsMapper_OmitsMoneyFields_WhenIncludeAmountsIsFalse()
    {
        var contract = ClientContract.CreateDraft(
            TenantA, ProjectId, "CT-2026-0001", ClientPartyId, "Tower A",
            ContractType.Measure, "EGP", DefaultTerms(100_000m), null, ActorId, Now).Value;

        var hidden = contract.ToDetailDto(includeAmounts: false);
        Assert.Null(hidden.OriginalContractValue);
        Assert.Null(hidden.CurrentContractValue);
        Assert.Null(hidden.CurrentVersion!.ContractValue);

        var visible = contract.ToDetailDto(includeAmounts: true);
        Assert.Equal(100_000m, visible.OriginalContractValue);
        Assert.Equal(100_000m, visible.CurrentVersion!.ContractValue);
    }

    [Fact]
    public void ContractsMapper_BuildsHierarchicalTree()
    {
        var contractId = Guid.NewGuid();
        var root = BoqItem.Create(TenantA, contractId, null, "1", BoqItemKind.Group, "G1", "Group 1", null, 0, 0, null, null, 10, null, ActorId, Now).Value;
        var child = BoqItem.Create(TenantA, contractId, root.Id, "1.1", BoqItemKind.Item, "I1", "Item 1", "m3", 5, 10, null, null, 20, null, ActorId, Now).Value;

        var tree = ContractsMapper.BuildTree([child, root], includeAmounts: true);
        var rootNode = Assert.Single(tree);
        Assert.Equal("1", rootNode.Item.ItemNo);
        var childNode = Assert.Single(rootNode.Children);
        Assert.Equal("1.1", childNode.Item.ItemNo);
    }
}
