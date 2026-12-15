using System.Text.Json;
using Construction.Kernel.Tenancy;
using Construction.Messaging;
using Construction.Platform.Contracts;
using Construction.Procurement.Contracts;
using Construction.Procurement.Core.Application.Ports;
using Construction.Procurement.Core.Domain.PurchaseRequests;
using Construction.Procurement.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Construction.Procurement.Infrastructure.Outbox;

internal sealed class ApprovalOutcomeConsumer(
    IProcessedEventStore eventStore,
    ITenantSetter tenantSetter,
    IServiceScopeFactory scopeFactory) : IdempotentConsumer<ApprovalOutcomeEvent>(eventStore, tenantSetter)
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public override string ModuleCode => "procurement";

    public override string ConsumerName => "procurement.purchase_request_approval_outcome";

    protected override async Task HandleInTransactionAsync(
        EventEnvelope<ApprovalOutcomeEvent> envelope,
        IConsumerTransactionContext context,
        CancellationToken cancellationToken)
    {
        var approval = envelope.Payload;
        var isPurchaseRequest = string.Equals(
            approval.RecordType, IProcurementPlatformGateway.RecordType, StringComparison.Ordinal);
        var isPurchaseOrder = string.Equals(
            approval.RecordType, ProcurementApprovalRecordTypes.PurchaseOrder, StringComparison.Ordinal);
        var isPaymentBatch = string.Equals(
            approval.RecordType, ProcurementApprovalRecordTypes.PaymentBatch, StringComparison.Ordinal);
        var isSupplierInvoice = string.Equals(
            approval.RecordType, ProcurementDocumentTypes.SupplierInvoice, StringComparison.Ordinal);
        if (!isPurchaseRequest && !isPurchaseOrder && !isPaymentBatch && !isSupplierInvoice)
        {
            return;
        }

        if (context.DbConnection is null || context.DbTransaction is null)
        {
            throw new InvalidOperationException("The Procurement approval consumer requires an ADO.NET transaction.");
        }

        await using (var setTenant = context.DbConnection.CreateCommand())
        {
            setTenant.Transaction = context.DbTransaction;
            setTenant.CommandText = "SELECT set_config('app.tenant_id', @tenantId, true);";
            var tenantParameter = setTenant.CreateParameter();
            tenantParameter.ParameterName = "tenantId";
            tenantParameter.Value = envelope.TenantId.ToString();
            setTenant.Parameters.Add(tenantParameter);
            await setTenant.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
        }

        using var scope = scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ProcurementDbContext>();
        db.Database.SetDbConnection(context.DbConnection, contextOwnsConnection: false);
        await db.Database.UseTransactionAsync(context.DbTransaction, cancellationToken).ConfigureAwait(false);

        if (isPaymentBatch)
        {
            var batchActor = envelope.ActorId
                ?? throw new InvalidOperationException(
                    $"Approval '{approval.Id}' carries no approving actor.");
            var batches = scope.ServiceProvider.GetRequiredService<IPaymentBatchService>();
            await batches.ApplyApprovalOutcomeAsync(
                approval.RecordId,
                approval.Id,
                string.Equals(approval.Status, "approved", StringComparison.Ordinal),
                batchActor,
                approval.Comment,
                cancellationToken).ConfigureAwait(false);
            return;
        }

        if (isSupplierInvoice)
        {
            var actorId = envelope.ActorId
                ?? throw new InvalidOperationException(
                    $"Approval '{approval.Id}' carries no approving actor.");
            var invoices = scope.ServiceProvider.GetRequiredService<ISupplierInvoiceService>();
            await invoices.ApplyApprovalOutcomeAsync(
                approval.RecordId,
                approval.Id,
                string.Equals(approval.Status, "approved", StringComparison.Ordinal),
                actorId,
                approval.Comment,
                cancellationToken).ConfigureAwait(false);
            return;
        }

        if (isPurchaseOrder)
        {
            var actorId = envelope.ActorId
                ?? throw new InvalidOperationException(
                    $"Approval '{approval.Id}' carries no approving actor.");
            var orders = scope.ServiceProvider.GetRequiredService<IPurchaseOrderService>();
            await orders.ApplyApprovalOutcomeAsync(
                approval.RecordId,
                approval.Id,
                string.Equals(approval.Status, "approved", StringComparison.Ordinal),
                actorId,
                approval.Comment,
                cancellationToken).ConfigureAwait(false);
            return;
        }

        var request = await db.PurchaseRequests
            .Include(purchaseRequest => purchaseRequest.Items)
            .SingleOrDefaultAsync(purchaseRequest => purchaseRequest.Id == approval.RecordId, cancellationToken)
            .ConfigureAwait(false);

        if (request is null)
        {
            throw new InvalidOperationException(
                $"Approval '{approval.Id}' refers to missing purchase request '{approval.RecordId}'.");
        }

        if (request.Status != PurchaseRequestStatus.Submitted || request.ApprovalInstanceId != approval.Id)
        {
            return;
        }

        if (string.Equals(approval.Status, "approved", StringComparison.Ordinal))
        {
            request.Approve(request.BudgetResult ?? BudgetReviewResult.NotChecked, approval.Comment);
            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            await PublishApprovedAsync(db, context, envelope, request, cancellationToken).ConfigureAwait(false);
        }
        else if (string.Equals(approval.Status, "rejected", StringComparison.Ordinal))
        {
            if (string.IsNullOrWhiteSpace(approval.Comment))
            {
                throw new InvalidOperationException("A rejected Procurement approval must include a reason.");
            }

            request.Reject(approval.Comment);
            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }
    }

    private static async Task PublishApprovedAsync(
        ProcurementDbContext db,
        IConsumerTransactionContext context,
        EventEnvelope<ApprovalOutcomeEvent> envelope,
        PurchaseRequest request,
        CancellationToken cancellationToken)
    {
        var payload = new PurchaseRequestApprovedEvent(
            request.Id,
            request.PrNumber ?? throw new InvalidOperationException("A manual purchase request must have a number."),
            request.ProjectId,
            request.Items.Select(item => new PurchaseRequestApprovedLine(
                item.Id,
                item.WorkPackageId ?? throw new InvalidOperationException("A manual purchase request line must have a work package."),
                item.CostCodeId ?? throw new InvalidOperationException("A manual purchase request line must have a cost code."),
                item.MaterialId,
                item.Description,
                item.RequestedQuantity.Amount,
                item.RequestedQuantity.Unit,
                ToSnakeCase(item.SourcingRoute.ToString()))).ToArray());

        await using var command = context.DbConnection!.CreateCommand();
        command.Transaction = context.DbTransaction;
        command.CommandText = """
            INSERT INTO platform.outbox
                (id, tenant_id, aggregate_type, aggregate_id, aggregate_version, type, payload,
                 occurred_at, attempts, next_attempt_at, correlation_id, causation_id, actor_id, project_id)
            VALUES
                (@id, @tenantId, 'purchase_request', @aggregateId, @aggregateVersion, @type, @payload::jsonb,
                 now(), 0, now(), @correlationId, @causationId, @actorId, @projectId);
            """;

        Add(command, "id", Guid.CreateVersion7());
        Add(command, "tenantId", request.TenantId.Value);
        Add(command, "aggregateId", request.Id);
        Add(command, "aggregateVersion", (long)request.RowVersion);
        Add(command, "type", PurchaseRequestApprovedEvent.EventTypeName);
        Add(command, "payload", JsonSerializer.Serialize(payload, JsonOptions));
        Add(command, "correlationId", envelope.CorrelationId == Guid.Empty ? Guid.CreateVersion7() : envelope.CorrelationId);
        Add(command, "causationId", envelope.EventId);
        Add(command, "actorId", (object?)envelope.ActorId ?? DBNull.Value);
        Add(command, "projectId", request.ProjectId);
        await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
    }

    private static string ToSnakeCase(string value)
    {
        var chars = new List<char>(value.Length + 4);
        foreach (var character in value)
        {
            if (char.IsUpper(character) && chars.Count > 0)
            {
                chars.Add('_');
            }

            chars.Add(char.ToLowerInvariant(character));
        }

        return new string(chars.ToArray());
    }

    private static void Add(System.Data.Common.DbCommand command, string name, object value)
    {
        var parameter = command.CreateParameter();
        parameter.ParameterName = name;
        parameter.Value = value;
        command.Parameters.Add(parameter);
    }
}
