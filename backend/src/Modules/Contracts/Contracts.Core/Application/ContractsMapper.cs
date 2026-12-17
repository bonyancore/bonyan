using Construction.Contracts.Contracts.Dtos;
using Construction.Contracts.Core.Domain;

namespace Construction.Contracts.Core.Application;

/// <summary>
/// Maps Contracts domain entities to DTOs while enforcing <c>BR-CON-28</c> money-field omission
/// when <paramref name="includeAmounts"/> is false.
/// </summary>
public static class ContractsMapper
{
    public static ContractSummaryDto ToSummaryDto(this ClientContract contract, bool includeAmounts) =>
        new(
            contract.Id,
            contract.ContractNumber,
            contract.ProjectId,
            contract.ClientPartyId,
            contract.Title,
            contract.ContractType.ToDbString(),
            contract.Status.ToDbString(),
            contract.Currency,
            includeAmounts ? contract.OriginalContractValue : null,
            includeAmounts ? contract.CurrentContractValue : null,
            contract.SignedDate,
            new DateTimeOffset(DateTime.SpecifyKind(contract.CreatedAt, DateTimeKind.Utc)),
            contract.RowVersion);

    public static ContractVersionDto ToDto(this ContractVersion version, bool includeAmounts) =>
        new(
            version.Id,
            version.ContractId,
            version.Version,
            version.SupersedesId,
            version.IsCurrent,
            version.ChangeReason,
            version.Status,
            includeAmounts ? version.ContractValue : null,
            version.StartDate,
            version.CompletionDate,
            version.DefectsLiabilityMonths,
            version.PaymentTermsDays,
            version.ApplicationCycleDay,
            includeAmounts ? version.AdvancePct : null,
            includeAmounts ? version.AdvanceRecoveryPct : null,
            includeAmounts ? version.RetentionPct : null,
            includeAmounts ? version.RetentionCapPct : null,
            version.VatTaxCodeId,
            includeAmounts ? version.VatRatePct : null,
            version.CertificateRoundingScale,
            includeAmounts ? version.LatePenaltyPctPerWeek : null,
            includeAmounts ? version.LatePenaltyCapPct : null,
            includeAmounts ? version.VoCumulativeAlertPct : null,
            version.SignedAt,
            version.SignedBy,
            version.TermsJson,
            version.RowVersion);

    public static ContractDetailDto ToDetailDto(this ClientContract contract, bool includeAmounts)
    {
        var versions = contract.Versions
            .OrderBy(v => v.Version)
            .Select(v => v.ToDto(includeAmounts))
            .ToArray();

        var current = contract.CurrentVersionId.HasValue
            ? versions.FirstOrDefault(v => v.Id == contract.CurrentVersionId.Value)
            : versions.LastOrDefault();

        return new ContractDetailDto(
            contract.Id,
            contract.ContractNumber,
            contract.ProjectId,
            contract.ClientPartyId,
            contract.Title,
            contract.ContractType.ToDbString(),
            contract.Status.ToDbString(),
            contract.CurrentVersionId,
            contract.ExternalRef,
            contract.Currency,
            contract.SignedDate,
            contract.ClosedDate,
            includeAmounts ? contract.OriginalContractValue : null,
            includeAmounts ? contract.CurrentContractValue : null,
            contract.ImportBatchId,
            current,
            versions,
            contract.RowVersion);
    }

    public static BoqItemDto ToDto(this BoqItem item, bool includeAmounts) =>
        new(
            item.Id,
            item.ContractId,
            item.ParentId,
            item.ItemNo,
            item.Kind.ToDbString(),
            item.DescriptionAr,
            item.DescriptionEn,
            item.UnitCode,
            item.OriginalQty,
            item.CurrentQty,
            includeAmounts ? item.OriginalRate : null,
            includeAmounts ? item.CurrentRate : null,
            includeAmounts ? item.OriginalAmount : null,
            includeAmounts ? item.CurrentAmount : null,
            item.WorkPackageId,
            item.CostCodeId,
            item.SortOrder,
            item.ImportBatchId,
            item.RowVersion);

    public static IReadOnlyList<BoqTreeNodeDto> BuildTree(
        IEnumerable<BoqItem> items,
        bool includeAmounts)
    {
        var ordered = items
            .Where(i => !i.IsDeleted)
            .OrderBy(i => i.SortOrder)
            .ThenBy(i => i.ItemNo, StringComparer.Ordinal)
            .ToList();

        var byParent = ordered.ToLookup(i => i.ParentId);

        List<BoqTreeNodeDto> BuildChildren(Guid? parentId) =>
            byParent[parentId]
                .Select(item => new BoqTreeNodeDto(
                    item.ToDto(includeAmounts),
                    BuildChildren(item.Id)))
                .ToList();

        return BuildChildren(null);
    }
}
