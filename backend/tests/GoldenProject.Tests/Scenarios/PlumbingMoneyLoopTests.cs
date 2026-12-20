using System.Net;
using System.Net.Http.Json;
using Construction.Core.Contracts.Dtos;
using Construction.Core.Core.Application.Ports;
using Construction.Core.Infrastructure.Persistence;
using Construction.Cost.Contracts;
using Construction.Cost.Contracts.Ledger;
using Construction.GoldenProject.Tests.Seed;
using Construction.GoldenProject.Tests.Support;
using Construction.Kernel.Tenancy;
using Construction.Planning.Contracts.Dtos;
using Construction.Platform.Contracts;
using Construction.Platform.Contracts.Identity;
using Construction.Platform.Core.Application.Approvals;
using Construction.Platform.Core.Application.Files;
using Construction.Platform.Core.Application.Identity;
using Construction.Platform.Infrastructure.Files;
using Construction.Procurement.Contracts;
using Construction.Procurement.Contracts.Dtos;
using Construction.Reporting.Contracts;
using Construction.Reporting.Contracts.Dtos;
using Construction.Reporting.Core.Application;
using Construction.Reporting.Core.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Xunit;

namespace Construction.GoldenProject.Tests.Scenarios;

/// <summary>
/// GLD-202: Full end-to-end money loop through the HTTP API on the golden tenant:
/// Budget -> Baseline -> Site Request -> Purchase Request -> Purchase Order -> GRN -> Invoice ->
/// Payment -> Progress -> Cost Ledger &amp; Reporting Dashboard/Scorecard + ExceptionEngine.
/// </summary>
[Collection(GoldenTestGroup.Name)]
[Trait("Category", "Integration")]
public sealed class PlumbingMoneyLoopTests(GoldenFixture fixture)
{
    private const string CoreApi = "/api/v1/core";
    private const string PlanningApi = "/api/v1/planning";
    private const string ProcurementApi = "/api/v1/procurement";
    private const string CostApi = "/api/v1/cost";
    private const string ReportingApi = "/api/v1/reporting";

    private sealed record ScenarioSetup(
        Guid ProjectId,
        Guid PlumbingWpId,
        Guid CostCodeId,
        DateOnly Today,
        DateOnly Day10,
        Guid ActA,
        Guid ActB,
        Guid StageId);

    private sealed record MoneyLoopResult(
        ScenarioSetup Setup,
        PurchaseOrderDetails PurchaseOrder,
        GoodsReceiptDetails GoodsReceipt,
        SupplierInvoiceDetails Invoice,
        PaymentBatchDetails PaymentBatch);

    [DockerFact]
    public async Task MoneyLoop_And_Exceptions_MatchGoldenNumbers_EndToEnd()
    {
        var api = new GoldenApiClient(fixture.Factory, fixture.Tenant);
        var result = await RunFullMoneyLoopAsync(api);
        var setup = result.Setup;

        using var manager = api.ForRole("project_manager");
        using var engineer = api.ForRole("cost_qs_engineer");
        using var finance = api.ForRole("finance_controller");
        using var superintendent = api.ForRole("superintendent");

        // Stage C: Spend states in Cost Ledger (900k / 540k / 450k / 300k).
        var ledger = await engineer.GetFromJsonAsync<LedgerSummary>(
            $"{CostApi}/ledger/summary?projectId={setup.ProjectId}");
        Assert.NotNull(ledger);
        Assert.Equal(GoldenNumbers.OpenCommitment, MeasureTotal(ledger, CostMeasure.Committed));
        Assert.Equal(GoldenNumbers.Accrued, MeasureTotal(ledger, CostMeasure.Accrued));
        Assert.Equal(GoldenNumbers.Invoiced, MeasureTotal(ledger, CostMeasure.Invoiced));
        Assert.Equal(GoldenNumbers.Paid, MeasureTotal(ledger, CostMeasure.Paid));
        Assert.Equal(GoldenNumbers.AccruedNotPaid, ledger.AccruedNotPaid);

        // Stage D & E: Earned value, schedule variance, forecast, and late status on Dashboard & Scorecard.
        var dashboard = await manager.GetFromJsonAsync<ProjectDashboardDto>(
            $"{ReportingApi}/projects/{setup.ProjectId}/dashboard");
        Assert.NotNull(dashboard);
        Assert.NotNull(dashboard.Cost);
        Assert.Equal(GoldenNumbers.PlannedPct / 100m, dashboard.PlannedPct);
        Assert.Equal(GoldenNumbers.ActualPct / 100m, dashboard.ActualPct);
        Assert.Equal(GoldenNumbers.Bac, dashboard.Cost.Budget);
        Assert.Equal(GoldenNumbers.OpenCommitment, dashboard.Cost.Committed);
        Assert.Equal(GoldenNumbers.Accrued, dashboard.Cost.Accrued);
        Assert.Equal(GoldenNumbers.Invoiced, dashboard.Cost.Invoiced);
        Assert.Equal(GoldenNumbers.Paid, dashboard.Cost.Paid);
        Assert.Equal(GoldenNumbers.Cpi, Math.Round(dashboard.Cost.Cpi!.Value, 4, MidpointRounding.AwayFromZero));
        Assert.Equal(GoldenNumbers.Spi, Math.Round(dashboard.Cost.Spi!.Value, 4, MidpointRounding.AwayFromZero));
        Assert.Equal(GoldenNumbers.Eac, Math.Round(dashboard.Cost.Eac!.Value, 2, MidpointRounding.AwayFromZero));
        Assert.Equal(GoldenNumbers.Overrun, Math.Round(dashboard.Cost.Overrun!.Value, 2, MidpointRounding.AwayFromZero));
        Assert.Equal(1, dashboard.TradesLate);

        var row = await manager.GetFromJsonAsync<TradeScorecardRowDto>(
            $"{ReportingApi}/projects/{setup.ProjectId}/trade-scorecard/{setup.PlumbingWpId}");
        Assert.NotNull(row);
        Assert.NotNull(row.Cost);
        Assert.Equal(GoldenNumbers.Status, row.Status);
        Assert.Contains("spi_below_late", row.StatusReasons);
        Assert.Contains("cpi_below_risk", row.StatusReasons);
        Assert.Equal(GoldenNumbers.Pv, row.Cost.Pv);
        Assert.Equal(GoldenNumbers.Ev, row.Cost.Ev);
        Assert.Equal(GoldenNumbers.Cpi, Math.Round(row.Cost.Cpi!.Value, 4, MidpointRounding.AwayFromZero));
        Assert.Equal(GoldenNumbers.Spi, Math.Round(row.Cost.Spi!.Value, 4, MidpointRounding.AwayFromZero));
        Assert.Equal(GoldenNumbers.Eac, Math.Round(row.Cost.Eac!.Value, 2, MidpointRounding.AwayFromZero));
        Assert.Equal(GoldenNumbers.Overrun, Math.Round(row.Cost.Overrun!.Value, 2, MidpointRounding.AwayFromZero));

        // Visibility check (BR-RPT-07): superintendent gets no cost object.
        var supJson = await superintendent.GetStringAsync(
            $"{ReportingApi}/projects/{setup.ProjectId}/dashboard");
        Assert.DoesNotContain("\"cost\"", supJson, StringComparison.Ordinal);

        // Link RPT-202: ExceptionEngine flags trade_spi_low and trade_cpi_low on the plumbing trade.
        await EvaluateProjectExceptionsAsync(fixture.Tenant.TenantId, setup.ProjectId, setup.Today);
        var exceptions = await finance.GetFromJsonAsync<List<ExceptionDto>>(
            $"{ReportingApi}/exceptions?projectId={setup.ProjectId}");
        Assert.NotNull(exceptions);
        Assert.Contains(exceptions, x => x.RuleCode == ExceptionRuleCodes.TradeSpiLow && x.WorkPackageId == setup.PlumbingWpId);
        Assert.Contains(exceptions, x => x.RuleCode == ExceptionRuleCodes.TradeCpiLow && x.WorkPackageId == setup.PlumbingWpId);

        // Every published integration event was dispatched cleanly.
        await AssertNoUndispatchedOutboxEventsAsync();
    }

    [DockerFact]
    public async Task WrongRole_Is403_OnEverySensitiveStep()
    {
        var api = new GoldenApiClient(fixture.Factory, fixture.Tenant);
        var golden = fixture.Tenant;
        var (projectId, plumbingWpId, costCodeId) = await CreateActiveProjectAsync(
            golden, "مشروع صلاحيات 202", "GLD-202 RBAC Project");
        await AddMembersAsync(
            golden.TenantId,
            projectId,
            golden.Users["tenant_admin"],
            golden.Users["project_manager"],
            golden.Users["superintendent"],
            golden.Users["foreman"]);

        using var foreman = api.ForRole("foreman");
        using var superintendent = api.ForRole("superintendent");
        var today = DateOnly.FromDateTime(DateTime.UtcNow);

        // Foreman cannot read reporting dashboard, create PO, post invoice, or create payment batch.
        Assert.Equal(
            HttpStatusCode.Forbidden,
            await GoldenApiClient.StatusAsync(foreman, HttpMethod.Get,
                $"{ReportingApi}/projects/{projectId}/dashboard"));

        using var poResp = await GoldenApiClient.RequestAsync(foreman, HttpMethod.Post,
            $"{ProcurementApi}/purchase-orders",
            BuildPurchaseOrderRequest(projectId, golden.SupplierPartyId, null, null, null, plumbingWpId, costCodeId, today));
        Assert.True(poResp.StatusCode == HttpStatusCode.Forbidden,
            $"Expected 403 on PO create for foreman, got {(int)poResp.StatusCode}: {await poResp.Content.ReadAsStringAsync()}");

        Assert.Equal(
            HttpStatusCode.Forbidden,
            await GoldenApiClient.StatusAsync(foreman, HttpMethod.Post,
                $"{ProcurementApi}/supplier-invoices/{Guid.NewGuid()}/post"));

        Assert.Equal(
            HttpStatusCode.Forbidden,
            await GoldenApiClient.StatusAsync(foreman, HttpMethod.Post,
                $"{ProcurementApi}/payment-batches",
                new CreatePaymentBatchRequest(projectId, GoldenData.Currency, [])));

        // Superintendent cannot create PO or create payment batch.
        Assert.Equal(
            HttpStatusCode.Forbidden,
            await GoldenApiClient.StatusAsync(superintendent, HttpMethod.Post,
                $"{ProcurementApi}/purchase-orders",
                BuildPurchaseOrderRequest(projectId, golden.SupplierPartyId, null, null, null, plumbingWpId, costCodeId, today)));

        Assert.Equal(
            HttpStatusCode.Forbidden,
            await GoldenApiClient.StatusAsync(superintendent, HttpMethod.Post,
                $"{ProcurementApi}/payment-batches",
                new CreatePaymentBatchRequest(projectId, GoldenData.Currency, [])));
    }

    private async Task<MoneyLoopResult> RunFullMoneyLoopAsync(GoldenApiClient api)
    {
        var golden = fixture.Tenant;
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var (start, _, day10) = GoldenDates.HalfwayTwentyWorkingDayWindow(today);

        var (projectId, plumbingWpId, costCodeId) = await CreateActiveProjectAsync(
            golden, "مشروع الحلقة المالية 202", "GLD-202 Money Loop");

        await AddMembersAsync(
            golden.TenantId,
            projectId,
            golden.Users["tenant_admin"],
            golden.Users["owner_executive"],
            golden.Users["project_manager"],
            golden.Users["cost_qs_engineer"],
            golden.Users["procurement_officer"],
            golden.Users["finance_controller"],
            golden.Users["superintendent"]);

        using var admin = api.ForRole("tenant_admin");
        using var owner = api.ForRole("owner_executive");
        using var manager = api.ForRole("project_manager");
        using var engineer = api.ForRole("cost_qs_engineer");
        using var buyer = api.ForRole("procurement_officer");
        using var finance = api.ForRole("finance_controller");
        using var superintendent = api.ForRole("superintendent");

        // 0. Configure project-scoped approval policies for PR, PO, and PaymentBatch.
        var ownerId = golden.Users["owner_executive"];
        await EnsureApprovalPolicyAsync(admin, "gld202-pr", IProcurementPlatformGateway.RecordType, projectId, ownerId);
        await EnsureApprovalPolicyAsync(admin, "gld202-po", ProcurementApprovalRecordTypes.PurchaseOrder, projectId, ownerId);
        await EnsureApprovalPolicyAsync(admin, "gld202-si", ProcurementDocumentTypes.SupplierInvoice, projectId, ownerId);
        await EnsureApprovalPolicyAsync(admin, "gld202-pay", ProcurementApprovalRecordTypes.PaymentBatch, projectId, ownerId);

        // Ensure the golden supplier is approved in Procurement for PO issuance.
        await GoldenApiClient.SendAsync<SupplierProfileDetails>(
            buyer,
            HttpMethod.Post,
            $"{ProcurementApi}/suppliers/{golden.SupplierPartyId}/status",
            new ChangeSupplierStatus("approved", "Approve golden supplier for GLD-202"));
        await OutboxDrain.RunAsync(fixture.Factory.Services);

        // 1. Approve Budget = 1,200,000 EGP on Plumbing WP.
        await ApproveBudgetAsync(engineer, owner, projectId, plumbingWpId, costCodeId);

        // 2. Baseline 20-working-day schedule at day 10 -> PV = 600,000 (50%).
        var (actA, actB, stageId) = await SetupHalfwayBaselineAsync(manager, projectId, plumbingWpId, start, today);

        // 3. Stage A: Site Request -> Purchase Request -> Purchase Order (1000 * 900 = 900,000).
        var sr = await GoldenApiClient.SendAsync<SiteRequestDto>(
            superintendent,
            HttpMethod.Post,
            $"{PlanningApi}/site-requests",
            new CreateSiteRequestInput(
                projectId,
                plumbingWpId,
                actA,
                null,
                Guid.NewGuid(),
                today,
                "material",
                "normal",
                GoldenData.Currency,
                [new SiteRequestLineInput(costCodeId, golden.PipeId, "PPR piping supply & install", 1_000m, "m2", today, 900m)]));
        var srSubmitted = await GoldenApiClient.SendAsync<SiteRequestDto>(
            superintendent,
            HttpMethod.Post,
            $"{PlanningApi}/site-requests/{sr.Id}/submit",
            null,
            GoldenApiClient.Tag(sr.RowVersion));
        await GoldenApiClient.SendAsync<SiteRequestDto>(
            manager,
            HttpMethod.Post,
            $"{PlanningApi}/site-requests/{sr.Id}/confirm",
            new ConfirmSiteRequestInput(null, false),
            GoldenApiClient.Tag(srSubmitted.RowVersion));

        var pr = await GoldenApiClient.SendAsync<PurchaseRequestDetails>(
            buyer,
            HttpMethod.Post,
            $"{ProcurementApi}/purchase-requests",
            new CreatePurchaseRequest(
                projectId,
                GoldenData.Currency,
                [new CreatePurchaseRequestLine(plumbingWpId, costCodeId, golden.PipeId, "PPR piping supply & install", 1_000m, "m2", day10, 900m)],
                "normal",
                "GLD-202 PR"));
        var prSubmitted = await GoldenApiClient.SendAsync<PurchaseRequestDetails>(
            buyer,
            HttpMethod.Post,
            $"{ProcurementApi}/purchase-requests/{pr.Id}/submit",
            null,
            GoldenApiClient.Tag(pr.RowVersion));
        if (prSubmitted.ApprovalInstanceId is Guid prApprovalId)
        {
            await ApproveInstanceAsync(owner, prApprovalId, "approve GLD-202 PR");
            await OutboxDrain.RunAsync(fixture.Factory.Services);
        }

        var po = await GoldenApiClient.SendAsync<PurchaseOrderDetails>(
            buyer,
            HttpMethod.Post,
            $"{ProcurementApi}/purchase-orders",
            BuildPurchaseOrderRequest(projectId, golden.SupplierPartyId, pr.Id, pr.Lines[0].Id, golden.PipeId, plumbingWpId, costCodeId, day10));
        var poSubmitted = await GoldenApiClient.SendAsync<PurchaseOrderDetails>(
            buyer,
            HttpMethod.Post,
            $"{ProcurementApi}/purchase-orders/{po.Id}/submit",
            null,
            GoldenApiClient.Tag(po.RowVersion));
        if (poSubmitted.ApprovalInstanceId is Guid poApprovalId)
        {
            await ApproveInstanceAsync(owner, poApprovalId, "approve GLD-202 PO");
            await OutboxDrain.RunAsync(fixture.Factory.Services);
            poSubmitted = (await buyer.GetFromJsonAsync<PurchaseOrderDetails>($"{ProcurementApi}/purchase-orders/{po.Id}"))!;
        }

        var poIssued = await GoldenApiClient.SendAsync<PurchaseOrderDetails>(
            buyer,
            HttpMethod.Post,
            $"{ProcurementApi}/purchase-orders/{po.Id}/issue",
            null,
            GoldenApiClient.Tag(poSubmitted.RowVersion));
        await OutboxDrain.RunAsync(fixture.Factory.Services);

        var poLine = poIssued.Versions
            .Single(v => v.VersionNo == poIssued.CurrentVersionNo)
            .Lines[0];

        // 4. Stage B: GRN (600 * 900 = 540,000) -> Invoice (500 * 900 = 450,000) -> Payment (300,000).
        var deliveryNoteFileId = await UploadEvidenceFileAsync(superintendent, projectId);
        var grn = await GoldenApiClient.SendAsync<GoodsReceiptDetails>(
            superintendent,
            HttpMethod.Post,
            $"{ProcurementApi}/goods-receipts",
            new CreateGoodsReceiptRequest(
                projectId,
                poIssued.Id,
                Guid.NewGuid(),
                today,
                golden.Users["superintendent"],
                null,
                null,
                "DN-GLD-202",
                null,
                "GLD-202 receipt",
                [new CreateGoodsReceiptLine(poLine.Id, poLine.LineNo, 600m, 600m, 0m, "m2", "good")],
                [new GoodsReceiptAttachmentRequest(deliveryNoteFileId, null, "delivery_note")]));
        var grnPosted = await GoldenApiClient.SendAsync<GoodsReceiptDetails>(
            superintendent,
            HttpMethod.Post,
            $"{ProcurementApi}/goods-receipts/{grn.Id}/post",
            new { acceptOverReason = (string?)null },
            GoldenApiClient.Tag(grn.RowVersion));
        await OutboxDrain.RunAsync(fixture.Factory.Services);

        var invoice = await GoldenApiClient.SendAsync<SupplierInvoiceDetails>(
            finance,
            HttpMethod.Post,
            $"{ProcurementApi}/supplier-invoices",
            new CreateSupplierInvoiceRequest(
                projectId,
                poIssued.Id,
                $"INV-GLD-{Guid.NewGuid():N}"[..16],
                today,
                GoldenData.Currency,
                0m,
                "GLD-202 invoice",
                [new CreateSupplierInvoiceLine(poLine.Id, poLine.LineNo, "PPR piping", 500m, "m2", 900m, 0m)],
                450_000m));
        var invoiceMatched = await GoldenApiClient.SendAsync<SupplierInvoiceDetails>(
            finance,
            HttpMethod.Post,
            $"{ProcurementApi}/supplier-invoices/{invoice.Id}/rematch",
            null,
            GoldenApiClient.Tag(invoice.RowVersion));
        var invoiceApproved = await GoldenApiClient.SendAsync<SupplierInvoiceDetails>(
            finance,
            HttpMethod.Post,
            $"{ProcurementApi}/supplier-invoices/{invoice.Id}/approve-for-payment",
            null,
            GoldenApiClient.Tag(invoiceMatched.RowVersion));
        if ((await owner.GetFromJsonAsync<List<ApprovalBacklogRowDto>>(
                $"{ReportingApi}/approval-backlog?projectId={projectId}"))
            ?.FirstOrDefault(x => x.RecordId == invoice.Id) is { } pendingSi)
        {
            await ApproveInstanceAsync(owner, pendingSi.InstanceId, "approve GLD-202 supplier invoice");
            await OutboxDrain.RunAsync(fixture.Factory.Services);
            invoiceApproved = (await finance.GetFromJsonAsync<SupplierInvoiceDetails>($"{ProcurementApi}/supplier-invoices/{invoice.Id}"))!;
        }
        var invoicePosted = await GoldenApiClient.SendAsync<SupplierInvoiceDetails>(
            finance,
            HttpMethod.Post,
            $"{ProcurementApi}/supplier-invoices/{invoice.Id}/post",
            null,
            GoldenApiClient.Tag(invoiceApproved.RowVersion));
        await OutboxDrain.RunAsync(fixture.Factory.Services);

        var batch = await GoldenApiClient.SendAsync<PaymentBatchDetails>(
            finance,
            HttpMethod.Post,
            $"{ProcurementApi}/payment-batches",
            new CreatePaymentBatchRequest(
                projectId,
                GoldenData.Currency,
                [new CreatePaymentRequest(
                    golden.SupplierPartyId,
                    today,
                    "cheque",
                    [new PaymentAllocationRequest(invoicePosted.Id, GoldenNumbers.Paid)])]));
        var batchSubmitted = await GoldenApiClient.SendAsync<PaymentBatchDetails>(
            finance,
            HttpMethod.Post,
            $"{ProcurementApi}/payment-batches/{batch.Id}/submit",
            null,
            GoldenApiClient.Tag(batch.RowVersion));
        if (batchSubmitted.ApprovalInstanceId is Guid batchApprovalId)
        {
            await ApproveInstanceAsync(owner, batchApprovalId, "approve GLD-202 payment");
            await OutboxDrain.RunAsync(fixture.Factory.Services);
            batchSubmitted = (await finance.GetFromJsonAsync<PaymentBatchDetails>($"{ProcurementApi}/payment-batches/{batch.Id}"))!;
        }

        var batchReleased = await GoldenApiClient.SendAsync<PaymentBatchDetails>(
            finance,
            HttpMethod.Post,
            $"{ProcurementApi}/payment-batches/{batch.Id}/release",
            null,
            GoldenApiClient.Tag(batchSubmitted.RowVersion));
        var payment = Assert.Single(batchReleased.Payments);
        var batchExecuted = await GoldenApiClient.SendAsync<PaymentBatchDetails>(
            finance,
            HttpMethod.Post,
            $"{ProcurementApi}/payment-batches/{batch.Id}/payments/{payment.Id}/execute",
            new RecordPaymentExecutionRequest(today, "CHK-GLD-202"),
            GoldenApiClient.Tag(batchReleased.RowVersion));
        await OutboxDrain.RunAsync(fixture.Factory.Services);

        // 5. Stage D: Verify 40% actual progress -> EV = 480,000, SPI = 0.80, status = late.
        foreach (var activityId in new[] { actA, actB })
        {
            var entry = await GoldenApiClient.SendAsync<ProgressEntryDto>(
                superintendent,
                HttpMethod.Post,
                $"{PlanningApi}/progress-entries",
                new CreateProgressEntryInput(
                    activityId,
                    today,
                    null,
                    null,
                    null,
                    [new StageProgressInput(stageId, 40m)]));
            await GoldenApiClient.SendAsync<ProgressEntryDto>(
                manager,
                HttpMethod.Post,
                $"{PlanningApi}/progress-entries/{entry.Id}/verify",
                new VerifyProgressEntryInput(null),
                GoldenApiClient.Tag(entry.RowVersion));
        }

        await OutboxDrain.RunAsync(fixture.Factory.Services);

        return new MoneyLoopResult(
            new ScenarioSetup(projectId, plumbingWpId, costCodeId, today, day10, actA, actB, stageId),
            poIssued,
            grnPosted,
            invoicePosted,
            batchExecuted);
    }

    private static CreatePurchaseOrderRequest BuildPurchaseOrderRequest(
        Guid projectId,
        Guid supplierId,
        Guid? sourcePrId,
        Guid? sourcePrLineId,
        Guid? materialId,
        Guid plumbingWpId,
        Guid costCodeId,
        DateOnly neededByDate) =>
        new(
            projectId,
            supplierId,
            sourcePrId is null ? "manual" : "purchase_request",
            sourcePrId,
            null,
            null,
            new PurchaseOrderVersionRequest(
                neededByDate,
                GoldenData.Currency,
                1m,
                0m,
                0m,
                0m,
                [
                    new PurchaseOrderLineRequest(
                        sourcePrLineId,
                        null,
                        materialId,
                        "PPR piping supply & install",
                        1_000m,
                        "m2",
                        900m,
                        0m,
                        0m,
                        plumbingWpId,
                        costCodeId,
                        neededByDate,
                        [new PurchaseOrderDeliverySlotRequest(neededByDate, 1_000m)])
                ]));

    private static decimal MeasureTotal(LedgerSummary summary, CostMeasure measure)
    {
        var name = measure.ToString().ToLowerInvariant();
        return summary.ByMeasure.FirstOrDefault(x => string.Equals(x.Measure, name, StringComparison.Ordinal))?.AmountBase ?? 0m;
    }

    private async Task ApproveBudgetAsync(
        HttpClient engineer,
        HttpClient owner,
        Guid projectId,
        Guid plumbingWpId,
        Guid costCodeId)
    {
        var draft = await GoldenApiClient.SendAsync<BudgetDto>(
            engineer,
            HttpMethod.Post,
            $"{CostApi}/budgets",
            new CreateBudgetRequest(projectId));

        await GoldenApiClient.SendAsync<BudgetDto>(
            engineer,
            HttpMethod.Put,
            $"{CostApi}/budgets/{draft.Id}/lines",
            new BulkBudgetLinesRequest(
                [new BudgetLineInput(plumbingWpId, costCodeId, 0m, 0m, GoldenNumbers.Bac, 0m, 0m)]),
            GoldenApiClient.Tag(draft.RowVersion));

        var submitted = await GoldenApiClient.SendAsync<BudgetDto>(
            engineer,
            HttpMethod.Post,
            $"{CostApi}/budgets/{draft.Id}/submit",
            null);

        if (submitted.ApprovalInstanceId is Guid approvalId)
        {
            await ApproveInstanceAsync(owner, approvalId, "approve GLD-202 budget");
        }

        await OutboxDrain.RunAsync(fixture.Factory.Services);
    }

    private static async Task EnsureApprovalPolicyAsync(
        HttpClient admin,
        string code,
        string recordType,
        Guid projectId,
        Guid approverUserId)
    {
        await GoldenApiClient.SendAsync<object>(
            admin,
            HttpMethod.Post,
            "/api/v1/platform/approvals/policies",
            new CreateApprovalPolicyRequest(
                Code: code,
                RecordType: recordType,
                MinAmount: 0m,
                MaxAmount: null,
                Currency: GoldenData.Currency,
                ProjectId: projectId,
                Trade: null,
                Priority: 10,
                EffectiveFrom: new DateOnly(2020, 1, 1),
                EffectiveTo: null,
                Steps: [new CreateApprovalStepRequest("user", [approverUserId], null)]));
    }

    private async Task<Guid> UploadEvidenceFileAsync(HttpClient client, Guid projectId)
    {
        var bytes = "%PDF-1.4\nGLD-202 delivery note"u8.ToArray();
        var upload = await GoldenApiClient.SendAsync<CreateUploadResponse>(
            client,
            HttpMethod.Post,
            "/api/v1/platform/files/uploads",
            new CreateUploadRequest("application/pdf", bytes.Length, "delivery_note", "dn-gld-202.pdf", null, null, projectId, null, null, null));
        var qIdx = upload.UploadUrl.IndexOf('?', StringComparison.Ordinal);
        var storageKey = upload.UploadUrl["memory://upload/".Length..(qIdx > 0 ? qIdx : upload.UploadUrl.Length)];
        using (var scope = fixture.Factory.Services.CreateScope())
        {
            var storage = (InMemoryObjectStorage)scope.ServiceProvider.GetRequiredService<IObjectStorage>();
            storage.Put(storageKey, bytes);
        }
        await GoldenApiClient.SendAsync<FileMetadataDto>(
            client,
            HttpMethod.Post,
            $"/api/v1/platform/files/{upload.FileId}/complete",
            null);
        using (var scope = fixture.Factory.Services.CreateScope())
        {
            using var _ = scope.ServiceProvider.GetRequiredService<ITenantSetter>().BeginScope(new TenantId(fixture.Tenant.TenantId));
            var scan = await scope.ServiceProvider.GetRequiredService<IFileService>().ScanAsync(upload.FileId);
            Assert.True(scan.IsSuccess, scan.IsFailure ? scan.Error.Message : null);
        }
        return upload.FileId;
    }

    private static async Task ApproveInstanceAsync(HttpClient approver, Guid approvalInstanceId, string comment)
    {
        var instanceUrl = $"/api/v1/platform/approvals/instances/{approvalInstanceId}";
        var instance = await approver.GetFromJsonAsync<ApprovalInstanceDto>(instanceUrl);
        await GoldenApiClient.SendNoContentAsync(
            approver,
            HttpMethod.Post,
            $"{instanceUrl}/approve",
            new ApprovalDecisionRequest(comment),
            GoldenApiClient.Tag(instance!.RowVersion));
    }

    private async Task<(Guid ActA, Guid ActB, Guid StageId)> SetupHalfwayBaselineAsync(
        HttpClient manager,
        Guid projectId,
        Guid plumbingWpId,
        DateOnly start,
        DateOnly today)
    {
        var schedule = await GoldenApiClient.SendAsync<ScheduleDto>(
            manager,
            HttpMethod.Post,
            $"{PlanningApi}/projects/{projectId}/schedule",
            new CreateScheduleRequest("GLD-202 Schedule", start, today));

        var actA = await AddTaskAsync(manager, schedule.Id, plumbingWpId, "A", 10);
        var actB = await AddTaskAsync(manager, schedule.Id, plumbingWpId, "B", 10);

        using (var schedResp = await manager.GetAsync($"{PlanningApi}/schedules/{schedule.Id}"))
        {
            await GoldenApiClient.SendAsync<ActivityDependencyDto>(
                manager,
                HttpMethod.Post,
                $"{PlanningApi}/activities/{actB}/dependencies",
                new CreateDependencyRequest(actA, "fs", 0),
                schedResp.Headers.ETag!.ToString());
        }

        using (var schedResp = await manager.GetAsync($"{PlanningApi}/schedules/{schedule.Id}"))
        {
            await GoldenApiClient.SendAsync<ScheduleDto>(
                manager,
                HttpMethod.Post,
                $"{PlanningApi}/schedules/{schedule.Id}/calculate",
                null,
                schedResp.Headers.ETag!.ToString());
        }

        var baseline = await GoldenApiClient.SendAsync<BaselineDto>(
            manager,
            HttpMethod.Post,
            $"{PlanningApi}/projects/{projectId}/baselines",
            new CreateBaselineRequest("Baseline 1"));

        await GoldenApiClient.SendAsync<BaselineDto>(
            manager,
            HttpMethod.Post,
            $"{PlanningApi}/baselines/{baseline.Id}/approve",
            new ApproveBaselineRequest(),
            GoldenApiClient.Tag(baseline.RowVersion));
        await OutboxDrain.RunAsync(fixture.Factory.Services);

        var stages = await GoldenApiClient.SendAsync<List<WorkPackageStageDto>>(
            manager,
            HttpMethod.Put,
            $"{PlanningApi}/work-packages/{plumbingWpId}/stages?projectId={projectId}",
            new ConfigureWorkPackageStagesInput([new WorkPackageStageInput("Rough-in", 100)]));

        return (actA, actB, stages[0].Id);
    }

    private static async Task<Guid> AddTaskAsync(
        HttpClient manager,
        Guid scheduleId,
        Guid workPackageId,
        string code,
        int durationWorkingDays)
    {
        var schedule = await manager.GetFromJsonAsync<ScheduleDto>($"{PlanningApi}/schedules/{scheduleId}");
        var activity = await GoldenApiClient.SendAsync<ActivityDto>(
            manager,
            HttpMethod.Post,
            $"{PlanningApi}/schedules/{scheduleId}/activities",
            new CreateActivityRequest(
                code,
                code,
                null,
                $"Task {code}",
                "task",
                durationWorkingDays,
                WorkPackageId: workPackageId,
                PlannedQuantity: 100,
                UnitCode: "m2"),
            GoldenApiClient.Tag(schedule!.RowVersion));
        return activity.Id;
    }

    private async Task<(Guid ProjectId, Guid PlumbingWpId, Guid CostCodeId)> CreateActiveProjectAsync(
        GoldenTenant golden,
        string nameAr,
        string nameEn)
    {
        var actor = golden.Users["tenant_admin"];
        await using var scope = fixture.Factory.Services.CreateAsyncScope();
        using var tenantScope = scope.ServiceProvider.GetRequiredService<ITenantSetter>()
            .BeginScope(TenantId.From(golden.TenantId));

        var projects = scope.ServiceProvider.GetRequiredService<IProjectService>();
        var project = (await projects.CreateAsync(
            actor,
            new CreateProjectRequest(
                nameAr,
                "commercial",
                GoldenData.Currency,
                NameEn: nameEn,
                ClientPartyId: golden.ClientPartyId,
                PlannedStartDate: new DateOnly(2026, 1, 1),
                PlannedEndDate: new DateOnly(2026, 12, 31)))).Value;

        if (project.Status == "draft")
        {
            Assert.True((await projects.StartSetupAsync(project.Id, actor)).IsSuccess);
        }

        var trades = (await scope.ServiceProvider.GetRequiredService<ITradeService>().ListTradesAsync()).Value;
        var plumbingTrade = trades.Single(t => t.Code == GoldenData.PlumbingTradeCode);
        var workPackages = scope.ServiceProvider.GetRequiredService<IWorkPackageService>();
        var plumbingWp = (await workPackages.CreateAsync(
            actor,
            new CreateWorkPackageRequest(
                project.Id,
                plumbingTrade.Id,
                "أعمال السباكة",
                "Plumbing",
                plumbingTrade.DefaultProgressMethod,
                plumbingTrade.IsTimeRelated))).Value;

        var costCodeId = (await scope.ServiceProvider.GetRequiredService<CoreDbContext>().CostCodes
            .AsNoTracking()
            .SingleAsync(c => c.Code == GoldenData.PlumbingSubcontractCostCode)).Id;

        Assert.True((await workPackages.SetCostCodesAsync(
            plumbingWp.Id,
            actor,
            new SetWorkPackageCostCodesRequest([costCodeId], costCodeId))).IsSuccess);

        var activation = await projects.ActivateAsync(
            project.Id,
            actor,
            new ActivateProjectRequest(
                DateOnly.FromDateTime(DateTime.UtcNow),
                "GLD-202 end-to-end money loop test project",
                Override: true),
            mayOverrideBlockers: true);
        Assert.True(activation.IsSuccess, activation.IsFailure ? activation.Error.Message : null);

        await OutboxDrain.RunAsync(fixture.Factory.Services);
        return (project.Id, plumbingWp.Id, costCodeId);
    }

    private async Task AddMembersAsync(Guid tenantId, Guid projectId, Guid adminId, params Guid[] userIds)
    {
        foreach (var userId in userIds)
        {
            await using var scope = fixture.Factory.Services.CreateAsyncScope();
            using var tenant = scope.ServiceProvider.GetRequiredService<ITenantSetter>()
                .BeginScope(TenantId.From(tenantId));
            var membership = scope.ServiceProvider.GetRequiredService<IProjectMembershipService>();
            var added = await membership.AddMemberAsync(
                tenantId,
                projectId,
                adminId,
                new AddProjectMemberRequest(userId));
            Assert.True(added.IsSuccess, added.IsFailure ? added.Error.Message : null);
        }
    }

    private async Task EvaluateProjectExceptionsAsync(Guid tenantId, Guid projectId, DateOnly asOf)
    {
        await using var scope = fixture.Factory.Services.CreateAsyncScope();
        using var tenantScope = scope.ServiceProvider.GetRequiredService<ITenantSetter>()
            .BeginScope(TenantId.From(tenantId));
        var engine = scope.ServiceProvider.GetRequiredService<IExceptionEngine>();
        await engine.EvaluateProjectAsync(projectId, asOf);
    }

    private async Task AssertNoUndispatchedOutboxEventsAsync()
    {
        await using var connection = new NpgsqlConnection(fixture.AdminConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(
            "SELECT coalesce(string_agg(DISTINCT type, ', '), '') FROM platform.outbox WHERE dispatched_at IS NULL",
            connection);
        var pending = (string)(await command.ExecuteScalarAsync())!;
        Assert.Equal(string.Empty, pending);
    }
}
