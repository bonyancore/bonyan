namespace Construction.Tenant.Isolation.Tests.Seed;

public sealed record TenantSeedData(
    Guid TenantId,
    string TenantCode,
    string Marker,
    Guid AdminUserId,
    Guid ApproverUserId,
    Guid CustomRoleId,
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
    Guid TradeTemplateId,
    Guid ApprovalPolicyId,
    Guid ApprovalInstanceId,
    Guid FileId,
    Guid ImportBatchId,
    Guid NotificationId,
    Guid NotificationTemplateId,
    string NumberSeriesCode,
    Guid DeadOutboxId,
    Guid AuditLogId,
    Guid ProjectMemberId,
    Guid ProjectMemberAuditLogId,
    Guid BudgetId,
    Guid EarnedValueSnapshotId,
    Guid CostPeriodId,
    Guid DocumentId,
    Guid ScheduleId,
    Guid BaselineId,
    Guid DailyReportId,
    Guid ProgressEntryId,
    Guid SiteRequestId,
    Guid PurchaseRequestId,
    Guid RfqId,
    Guid PurchaseOrderId,
    Guid GoodsReceiptId,
    Guid SupplierInvoiceId,
    Guid PaymentBatchId,
    Guid ReceivableId,
    Guid DateOverrideId,
    Guid FollowUpId,
    Guid WriteOffId,
    Guid BankStatementId,
    Guid PayableId,
    Guid ExceptionId,
    Guid ContractId,
    Guid ContractVersionId,
    Guid BoqItemId,
    Guid BoqImportBatchId,
    Guid MeasurementSheetId,
    Guid PaymentApplicationId,
    Guid CertificateId,
    Guid VariationId,
    Guid CashBankAccountId,
    Guid ChequeId,
    Guid CommitmentId,
    Guid PaymentProposalId,
    Guid PayrollPlanId,
    Guid PlannedItemId,
    Guid TaskId,
    Guid TaskCommentId,
    Guid ReturnNoteId,
    Guid GuaranteeId,
    Guid PunchItemId);

public sealed record TenantSeedContext(
    TenantSeedData TenantA,
    TenantSeedData TenantB)
{
    public static async Task<TenantSeedContext> SeedAllAsync(
        TenantIsolationFixture fixture,
        CancellationToken ct = default)
    {
        var a = await SeedOneAsync(fixture, "tnt-iso-a-" + Guid.NewGuid().ToString("N")[..8], "ISOA_" + Guid.NewGuid().ToString("N")[..8], ct);
        var b = await SeedOneAsync(fixture, "tnt-iso-b-" + Guid.NewGuid().ToString("N")[..8], "ISOB_" + Guid.NewGuid().ToString("N")[..8], ct);
        return new TenantSeedContext(a, b);
    }

    private static async Task<TenantSeedData> SeedOneAsync(
        TenantIsolationFixture fixture,
        string tenantCode,
        string marker,
        CancellationToken ct)
    {
        var platform = await PlatformTenantSeeder.SeedBaseAsync(fixture, tenantCode, marker, ct);
        var core = await CoreTenantSeeder.SeedAsync(
            fixture, platform.TenantId, platform.AdminUserId, platform.ApproverUserId, marker, ct);
        var (projectMemberId, projectMemberAuditLogId) = await PlatformTenantSeeder.SeedProjectMemberAsync(
            fixture, platform.TenantId, core.ProjectId, platform.AdminUserId, platform.AdminUserId, ct);
        var pdr = await PlanningDocsReportingSeeder.SeedAsync(
            fixture, platform.TenantId, platform.AdminUserId, core.ProjectId, core.WorkPackageId,
            core.ZoneId, platform.FileId, marker, ct);
        var pcc = await ProcurementCostCashSeeder.SeedAsync(
            fixture, platform.TenantId, platform.AdminUserId, core.ProjectId, core.WorkPackageId,
            core.CostCodeId, core.MaterialId, core.PartyId, platform.FileId, marker, ct);
        var contracts = await ContractsTenantSeeder.SeedAsync(
            fixture, platform.TenantId, platform.AdminUserId, core.ProjectId, core.PartyId,
            platform.FileId, marker, ct);
        var closeout = await CloseoutTenantSeeder.SeedAsync(
            fixture, platform.TenantId, platform.AdminUserId, core.ProjectId, core.WorkPackageId, marker, ct);

        return new TenantSeedData(
            platform.TenantId,
            platform.TenantCode,
            platform.Marker,
            platform.AdminUserId,
            platform.ApproverUserId,
            platform.CustomRoleId,
            core.ProjectId,
            core.DeletableProjectId,
            core.WorkPackageId,
            core.CostCodeId,
            core.ZoneId,
            core.UnitId,
            core.FromUnitCode,
            core.ToUnitCode,
            core.MaterialCategoryId,
            core.MaterialId,
            core.PartyId,
            core.PartyDuplicateCandidateId,
            core.PartyMergeLogId,
            core.TradeId,
            core.TradeTemplateId,
            platform.ApprovalPolicyId,
            platform.ApprovalInstanceId,
            platform.FileId,
            platform.ImportBatchId,
            platform.NotificationId,
            platform.NotificationTemplateId,
            platform.NumberSeriesCode,
            platform.DeadOutboxId,
            platform.AuditLogId,
            projectMemberId,
            projectMemberAuditLogId,
            pcc.BudgetId,
            pcc.EarnedValueSnapshotId,
            pcc.CostPeriodId,
            pdr.DocumentId,
            pdr.ScheduleId,
            pdr.BaselineId,
            pdr.DailyReportId,
            pdr.ProgressEntryId,
            pdr.SiteRequestId,
            pcc.PurchaseRequestId,
            pcc.RfqId,
            pcc.PurchaseOrderId,
            pcc.GoodsReceiptId,
            pcc.SupplierInvoiceId,
            pcc.PaymentBatchId,
            pcc.ReceivableId,
            pcc.DateOverrideId,
            pcc.FollowUpId,
            pcc.WriteOffId,
            pcc.BankStatementId,
            pcc.PayableId,
            pdr.ExceptionId,
            contracts.ContractId,
            contracts.ContractVersionId,
            contracts.BoqItemId,
            contracts.BoqImportBatchId,
            contracts.MeasurementSheetId,
            contracts.PaymentApplicationId,
            contracts.CertificateId,
            contracts.VariationId,
            pcc.CashBankAccountId,
            pcc.ChequeId,
            pcc.CommitmentId,
            pcc.PaymentProposalId,
            pcc.PayrollPlanId,
            pcc.PlannedItemId,
            platform.TaskId,
            platform.TaskCommentId,
            pcc.ReturnNoteId,
            contracts.GuaranteeId,
            closeout.PunchItemId);
    }
}
