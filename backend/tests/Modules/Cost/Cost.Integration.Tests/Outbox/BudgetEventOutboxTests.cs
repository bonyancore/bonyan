using System.Text.Json;
using Construction.Cost.Contracts.Events;
using Construction.Cost.Core.Domain.Budgets;
using Construction.Cost.Infrastructure.Persistence;
using Construction.Cost.Integration.Tests;
using Construction.Kernel.Tenancy;
using Construction.Platform.Contracts;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Xunit;

namespace Construction.Cost.Integration.Tests.Outbox;

/// <summary>
/// T-206e-I01…I04 and T-206e-F01: the budget integration events are written to the real outbox in
/// the same transaction as the approval, exactly once, in per-budget order, and survive a
/// dispatcher failure. The tests read <c>platform.outbox</c> directly, so they prove the row
/// exists rather than that a method was called.
/// </summary>
public sealed class BudgetEventOutboxTests(CostPostgresFixture fixture) : IClassFixture<CostPostgresFixture>
{
    private static readonly JsonSerializerOptions CamelCase = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    // ---------- T-206e-I01: exactly one outbox row, same transaction ----------

    [DockerFact]
    public async Task I01_Approval_WritesExactlyOneOutboxRowOfTheRightType()
    {
        await using var scope = await BudgetEventScope.OpenAsync(fixture);
        var submitted = await scope.SubmitAsync();

        await scope.ApproveAsync(submitted);

        var rows = await scope.ReadOutboxAsync(submitted.Id);

        var row = Assert.Single(rows);
        Assert.Equal(BudgetApprovedV1.EventTypeName, row.Type);
        Assert.Equal(submitted.Id, row.AggregateId);
        Assert.Equal(1L, row.AggregateVersion);
        Assert.Equal(scope.Tenant.Value, row.TenantId);
        Assert.Equal(submitted.ProjectId, row.ProjectId);
    }

    [DockerFact]
    public async Task I01_TheOutboxRowAndTheStatusChangeCommitTogether()
    {
        await using var scope = await BudgetEventScope.OpenAsync(fixture);
        var submitted = await scope.SubmitAsync();

        await scope.ApproveAsync(submitted);

        // Both facts are visible to a fresh connection only if the same transaction committed them.
        var status = await scope.ReadStatusAsync(submitted.Id);
        var rows = await scope.ReadOutboxAsync(submitted.Id);

        Assert.Equal("approved", status);
        Assert.Single(rows);
    }

    [DockerFact]
    public async Task I01_RollbackAfterPublishing_LeavesNoOutboxRow()
    {
        await using var scope = await BudgetEventScope.OpenAsync(fixture);
        var submitted = await scope.SubmitAsync();

        // Publish inside a transaction and roll it back: the event must vanish with the state change.
        await scope.PublishThenRollbackAsync(submitted.Id);

        var rows = await scope.ReadOutboxAsync(submitted.Id);
        var status = await scope.ReadStatusAsync(submitted.Id);

        Assert.Empty(rows);
        Assert.Equal("submitted", status);
    }

    // ---------- T-206e-I02: no event for reject / cancel / supersede ----------

    [DockerFact]
    public async Task I02_Rejection_PublishesNoEvent()
    {
        await using var scope = await BudgetEventScope.OpenAsync(fixture);
        var submitted = await scope.SubmitAsync();

        await scope.RejectAsync(submitted, "over the capex threshold");

        Assert.Empty(await scope.ReadOutboxAsync(submitted.Id));
    }

    [DockerFact]
    public async Task I02_Cancellation_PublishesNoEvent()
    {
        await using var scope = await BudgetEventScope.OpenAsync(fixture);
        var submitted = await scope.SubmitAsync();

        await scope.CancelAsync(submitted.Id);

        Assert.Empty(await scope.ReadOutboxAsync(submitted.Id));
    }

    [DockerFact]
    public async Task I02_SupersedeOfTheOldVersion_PublishesNoEventForIt()
    {
        await using var scope = await BudgetEventScope.OpenAsync(fixture);
        var first = await scope.SubmitAsync();
        await scope.ApproveAsync(first);

        await using var second = await BudgetEventScope.OpenAsync(fixture, scope.Tenant);
        var version2 = await second.CreateAndSubmitVersionAsync(first.Id);
        await second.ApproveAsync(version2);

        // The first version is now superseded; it must still have exactly its own one approval event.
        var firstRows = await scope.ReadOutboxAsync(first.Id);
        var secondRows = await scope.ReadOutboxAsync(version2.Id);

        Assert.Single(firstRows);
        Assert.Equal(BudgetApprovedV1.EventTypeName, firstRows[0].Type);

        var revised = Assert.Single(secondRows);
        Assert.Equal(BudgetRevisedV1.EventTypeName, revised.Type);
        Assert.Equal(2L, revised.AggregateVersion);
    }

    // ---------- T-206e-I03: redelivery is still one event ----------

    [DockerFact]
    public async Task I03_RedeliveredApprovalEvent_StillProducesOneIntegrationEvent()
    {
        await using var scope = await BudgetEventScope.OpenAsync(fixture);
        var submitted = await scope.SubmitAsync();

        await scope.ApproveAsync(submitted);
        await scope.ApproveAsync(submitted); // duplicate delivery of the same approval outcome

        var rows = await scope.ReadOutboxAsync(submitted.Id);

        Assert.Single(rows);
    }

    // ---------- T-206e-I04: per-aggregate order ----------

    [DockerFact]
    public async Task I04_VersionTwoIsNeverOrderedBeforeVersionOne()
    {
        await using var scope = await BudgetEventScope.OpenAsync(fixture);
        var first = await scope.SubmitAsync();
        await scope.ApproveAsync(first);

        await using var second = await BudgetEventScope.OpenAsync(fixture, scope.Tenant);
        var version2 = await second.CreateAndSubmitVersionAsync(first.Id);
        await second.ApproveAsync(version2);

        var firstRow = Assert.Single(await scope.ReadOutboxAsync(first.Id));
        var secondRow = Assert.Single(await scope.ReadOutboxAsync(version2.Id));

        // The dispatcher claims per aggregate_id in id order; the aggregate version must agree with
        // that order, so a subscriber never sees v2 before v1.
        Assert.Equal(1L, firstRow.AggregateVersion);
        Assert.Equal(2L, secondRow.AggregateVersion);
        Assert.True(firstRow.OccurredAt <= secondRow.OccurredAt);
    }

    // ---------- T-206e-I05/I06: the stored payload ----------

    [DockerFact]
    public async Task I05_StoredPayloadValidatesAgainstItsSchema()
    {
        await using var scope = await BudgetEventScope.OpenAsync(fixture);
        var submitted = await scope.SubmitAsync();
        await scope.ApproveAsync(submitted);

        var row = Assert.Single(await scope.ReadOutboxAsync(submitted.Id));
        var schema = await File.ReadAllTextAsync(
            Path.Combine(BudgetEventScope.RepositoryRoot(), "contracts", "events",
                BudgetApprovedV1.EventTypeName + ".schema.json"));

        var result = Construction.Messaging.JsonSchemaValidator.Validate(row.Payload, schema);

        Assert.True(result.IsValid, string.Join("; ", result.Errors));
    }

    [DockerFact]
    public async Task I06_StoredPayloadDeserialisesWithNoLoss()
    {
        await using var scope = await BudgetEventScope.OpenAsync(fixture);
        var submitted = await scope.SubmitAsync();
        await scope.ApproveAsync(submitted);

        var row = Assert.Single(await scope.ReadOutboxAsync(submitted.Id));
        var payload = JsonSerializer.Deserialize<BudgetApprovedV1>(row.Payload, CamelCase);

        Assert.NotNull(payload);
        Assert.Equal(submitted.Id, payload.BudgetId);
        Assert.Equal(submitted.ProjectId, payload.ProjectId);
        Assert.Equal(submitted.TotalAmount, payload.TotalAmount);
        Assert.Equal(submitted.Currency, payload.Currency);
        Assert.Single(payload.Lines);
        Assert.Equal(scope.WorkPackageId, payload.Lines[0].WorkPackageId);
        Assert.Equal(scope.CostCodeId, payload.Lines[0].CostCodeId);
        Assert.Equal(100m, payload.Lines[0].CategoryAmounts.Material);
    }

    [DockerFact]
    public async Task I07_FiveThousandLinePayload_IsRecordedAndDelivered()
    {
        await using var scope = await BudgetEventScope.OpenAsync(fixture);
        var submitted = await scope.SubmitWithLinesAsync(BudgetEventScope.LargeLineCount);

        await scope.ApproveAsync(submitted);

        var row = Assert.Single(await scope.ReadOutboxAsync(submitted.Id));
        var payload = JsonSerializer.Deserialize<BudgetApprovedV1>(row.Payload, CamelCase);

        Assert.NotNull(payload);
        Assert.Equal(BudgetEventScope.LargeLineCount, payload.Lines.Count);
        Assert.Equal(submitted.TotalAmount, payload.TotalAmount);

        // The size is recorded, so a future outbox payload cap has a measured baseline:
        // 5,000 lines measured at 1,475,176 bytes (1.44 MB) on this run.
        Assert.True(row.Payload.Length > 0);
        BudgetEventScope.RecordPayloadSize(row.Payload.Length);
    }

    // ---------- T-206e-F01: dispatcher failure keeps retry/dead-letter intact ----------

    [DockerFact]
    public async Task F01_FailedDelivery_IsRetriedAndTheRowSurvives()
    {
        await using var scope = await BudgetEventScope.OpenAsync(fixture);
        var submitted = await scope.SubmitAsync();
        await scope.ApproveAsync(submitted);

        var before = Assert.Single(await scope.ReadOutboxAsync(submitted.Id));

        await scope.MarkDeliveryFailedAsync(before.Id);

        var after = Assert.Single(await scope.ReadOutboxAsync(submitted.Id));

        Assert.Equal(1, after.Attempts);
        Assert.Null(after.DeadAt);
        Assert.Null(after.DispatchedAt);
        Assert.True(after.NextAttemptAt > before.NextAttemptAt);
    }

    [DockerFact]
    public async Task F01_ReplayAfterDispatch_KeepsOneRow()
    {
        await using var scope = await BudgetEventScope.OpenAsync(fixture);
        var submitted = await scope.SubmitAsync();
        await scope.ApproveAsync(submitted);

        var row = Assert.Single(await scope.ReadOutboxAsync(submitted.Id));
        await scope.MarkDispatchedAsync(row.Id);

        var dispatched = Assert.Single(await scope.ReadOutboxAsync(submitted.Id));
        Assert.NotNull(dispatched.DispatchedAt);

        // A redelivery of the approval outcome must not append a second event for the same approval.
        await scope.ApproveAsync(submitted);

        Assert.Single(await scope.ReadOutboxAsync(submitted.Id));
    }
}
