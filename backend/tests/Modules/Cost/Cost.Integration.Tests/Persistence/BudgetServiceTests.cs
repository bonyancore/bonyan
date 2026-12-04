using Construction.Cost.Contracts;
using Construction.Cost.Core.Application.Budgets;
using Construction.Core.Infrastructure;
using Construction.Cost.Infrastructure;
using Construction.Kernel;
using Construction.Kernel.Tenancy;
using Construction.Kernel.Users;
using Construction.Persistence.Tenancy;
using Construction.Platform.Contracts;
using Construction.Platform.Core.Application.Approvals;
using Construction.Platform.Infrastructure;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Construction.Cost.Integration.Tests.Persistence;

/// <summary>
/// The budget use cases through the real service, the real DbContext and the real platform gateway
/// (number series + approvals) — I04 onward of the CST-201 test plan.
/// </summary>
public sealed class BudgetServiceTests(CostPostgresFixture fixture) : IClassFixture<CostPostgresFixture>
{
    private static readonly Guid Project = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid WorkPackage = Guid.Parse("22222222-2222-2222-2222-222222222222");
    private static readonly Guid CostCode = Guid.Parse("33333333-3333-3333-3333-333333333333");

    private TenantId _currentTenant;

    [DockerFact]
    public async Task Create_StartsVersionOneDraft_WithNoLines()
    {
        await using var scope = await OpenAsync();

        var result = await scope.Service.CreateAsync(Guid.CreateVersion7(),
            new CreateBudgetRequest(scope.ProjectId));
            new CreateBudgetRequest(NewProject()));

        Assert.True(result.IsSuccess, Describe(result));
        Assert.Equal(1, result.Value.Version);
        Assert.Equal("draft", result.Value.Status);
        Assert.False(result.Value.IsCurrent);
        Assert.Equal(0m, result.Value.TotalAmount);
        Assert.Empty(result.Value.Lines);
        Assert.Null(result.Value.Number);
    }

    [DockerFact]
    public async Task Create_SecondDraftForTheSameProject_IsRejected()
    {
        await using var scope = await OpenAsync();
        var project = NewProject();

        Assert.True((await scope.Service.CreateAsync(Guid.CreateVersion7(),
            new CreateBudgetRequest(project))).IsSuccess);

        var second = await scope.Service.CreateAsync(Guid.CreateVersion7(),
            new CreateBudgetRequest(project));

        Assert.False(second.IsSuccess);
        Assert.Equal(CostErrorCodes.DraftExists, second.Error.Code);
    }

    [DockerFact]
    public async Task ReplaceLines_RecomputesTheTotalFromTheLines()
    {
        await using var scope = await OpenAsync();
        var created = await scope.Service.CreateAsync(Guid.CreateVersion7(),
            new CreateBudgetRequest(scope.ProjectId));
            new CreateBudgetRequest(NewProject()));
        Assert.True(created.IsSuccess, Describe(created));

        var replaced = await scope.Service.ReplaceLinesAsync(
            created.Value.Id,
            Guid.CreateVersion7(),
            unchecked((uint)created.Value.RowVersion),
            new BulkBudgetLinesRequest(
            [
                Line(scope, 100m, 50m, 0m, 0m, 0m),
                Line(scope, 0m, 25.5555m, 0m, 0m, 0.4445m, secondCostCode: true)
            ]));

        Assert.True(replaced.IsSuccess, Describe(replaced));
        Assert.Equal(2, replaced.Value.Lines.Count);
        Assert.Equal(176m, replaced.Value.TotalAmount);
    }

    [DockerFact]
    public async Task RemoveLine_DropsTheLineAndRecomputesTheTotal()
    {
        await using var scope = await OpenAsync();
        var created = await scope.Service.CreateAsync(Guid.CreateVersion7(),
            new CreateBudgetRequest(scope.ProjectId));
            new CreateBudgetRequest(NewProject()));
        var withLines = await scope.Service.ReplaceLinesAsync(
            created.Value.Id, Guid.CreateVersion7(), null,
            new BulkBudgetLinesRequest([
                Line(scope, 10m, 0m, 0m, 0m, 0m), Line(scope, 0m, 5m, 0m, 0m, 0m, secondCostCode: true)]));
        Assert.True(withLines.IsSuccess, Describe(withLines));

        var doomed = withLines.Value.Lines[0].Id;
        var removed = await scope.Service.RemoveLineAsync(
            created.Value.Id, doomed, unchecked((uint)withLines.Value.RowVersion));

        Assert.True(removed.IsSuccess, Describe(removed));
        Assert.Single(removed.Value.Lines);
        Assert.Equal(5m, removed.Value.TotalAmount);
    }

    /// <summary>
    /// G-201-2: a line that points at references the Core catalogue does not hold stays unverified, and
    /// submit refuses it with cost.reference_catalog_unavailable instead of accepting it unchecked.
    /// </summary>
    [DockerFact]
    public async Task Submit_WithAReferenceMissingFromTheCatalogue_IsRejected()
    {
        await using var scope = await OpenAsync();
        var created = await scope.Service.CreateAsync(Guid.CreateVersion7(),
            new CreateBudgetRequest(scope.ProjectId));
            new CreateBudgetRequest(NewProject()));
        Assert.True(created.IsSuccess, Describe(created));

        var unknown = new BudgetLineInput(
            Guid.CreateVersion7(), Guid.CreateVersion7(), 100m, 0m, 0m, 0m, 0m);
        var withLines = await scope.Service.ReplaceLinesAsync(
            created.Value.Id, Guid.CreateVersion7(), null, new BulkBudgetLinesRequest([unknown]));
        Assert.True(withLines.IsSuccess, Describe(withLines));

        await ProvisionBudgetPolicyAsync(scope);

        var submitted = await scope.Service.SubmitAsync(
            created.Value.Id, Guid.CreateVersion7(), unchecked((uint)withLines.Value.RowVersion));

        Assert.False(submitted.IsSuccess);
        Assert.Equal("cost.reference_catalog_unavailable", submitted.Error.Code);
    }

    [DockerFact]
    public async Task Submit_AllocatesTheNumberAndCreatesTheApprovalInstance()
    {
        await using var scope = await OpenAsync();
        var created = await scope.Service.CreateAsync(Guid.CreateVersion7(),
            new CreateBudgetRequest(scope.ProjectId));
            new CreateBudgetRequest(NewProject()));
        var withLines = await scope.Service.ReplaceLinesAsync(
            created.Value.Id, Guid.CreateVersion7(), null,
            new BulkBudgetLinesRequest([Line(scope, 1000m, 0m, 0m, 0m, 0m)]));
        Assert.True(withLines.IsSuccess, Describe(withLines));

        await ProvisionBudgetPolicyAsync(scope);

        var submitted = await scope.Service.SubmitAsync(
            created.Value.Id, Guid.CreateVersion7(), null);

        Assert.True(submitted.IsSuccess, Describe(submitted));
        Assert.Equal("submitted", submitted.Value.Status);
        Assert.StartsWith("BUD-", submitted.Value.Number, StringComparison.Ordinal);
        Assert.NotNull(submitted.Value.ApprovalInstanceId);

        // One submit produces exactly one approval instance (no duplicate, no orphan).
        var instances = await CountApprovalInstancesAsync(created.Value.Id);
        Assert.Equal(1L, instances);
    }

    [DockerFact]
    public async Task Submit_WithAStaleRowVersion_IsAPreconditionFailure()
    {
        await using var scope = await OpenAsync();
        var created = await scope.Service.CreateAsync(Guid.CreateVersion7(),
            new CreateBudgetRequest(scope.ProjectId));
            new CreateBudgetRequest(NewProject()));
        await scope.Service.ReplaceLinesAsync(
            created.Value.Id, Guid.CreateVersion7(), null,
            new BulkBudgetLinesRequest([Line(scope, 10m, 0m, 0m, 0m, 0m)]));

        var stale = await scope.Service.SubmitAsync(created.Value.Id, Guid.CreateVersion7(), 9999u);

        Assert.False(stale.IsSuccess);
        Assert.Equal(ErrorType.PreconditionFailed, stale.Error.Type);
    }

    [DockerFact]
    public async Task Submit_WithoutLines_IsRejectedAsIncomplete()
    {
        await using var scope = await OpenAsync();
        var created = await scope.Service.CreateAsync(Guid.CreateVersion7(),
            new CreateBudgetRequest(scope.ProjectId));
            new CreateBudgetRequest(NewProject()));

        var submitted = await scope.Service.SubmitAsync(created.Value.Id, Guid.CreateVersion7(), null);

        Assert.False(submitted.IsSuccess);
        Assert.Equal(CostErrorCodes.BudgetIncomplete, submitted.Error.Code);
    }

    [DockerFact]
    public async Task Cancel_MovesTheDraftToCancelled_AndSubmitThenFails()
    {
        await using var scope = await OpenAsync();
        var created = await scope.Service.CreateAsync(Guid.CreateVersion7(),
            new CreateBudgetRequest(scope.ProjectId));
            new CreateBudgetRequest(NewProject()));

        var cancelled = await scope.Service.CancelAsync(created.Value.Id, null);
        Assert.True(cancelled.IsSuccess, Describe(cancelled));
        Assert.Equal("cancelled", cancelled.Value.Status);

        var submitted = await scope.Service.SubmitAsync(created.Value.Id, Guid.CreateVersion7(), null);
        Assert.False(submitted.IsSuccess);
        Assert.Equal(CostErrorCodes.InvalidStateTransition, submitted.Error.Code);
    }

    [DockerFact]
    public async Task ReplaceLines_OnACancelledBudget_IsRejected()
    {
        await using var scope = await OpenAsync();
        var created = await scope.Service.CreateAsync(Guid.CreateVersion7(),
            new CreateBudgetRequest(scope.ProjectId));
            new CreateBudgetRequest(NewProject()));
        await scope.Service.CancelAsync(created.Value.Id, null);

        var replaced = await scope.Service.ReplaceLinesAsync(
            created.Value.Id, Guid.CreateVersion7(), null,
            new BulkBudgetLinesRequest([Line(scope, 1m, 0m, 0m, 0m, 0m)]));

        Assert.False(replaced.IsSuccess);
        Assert.Equal(CostErrorCodes.BudgetNotEditable, replaced.Error.Code);
    }

    [DockerFact]
    public async Task Get_ForAnotherTenantsBudget_IsNotFound()
    {
        await using var owner = await OpenAsync();
        var created = await owner.Service.CreateAsync(Guid.CreateVersion7(),
            new CreateBudgetRequest(owner.ProjectId));
            new CreateBudgetRequest(NewProject()));

        await using var stranger = await OpenAsync();

        var fetched = await stranger.Service.GetAsync(created.Value.Id);
        Assert.False(fetched.IsSuccess);
        Assert.Equal(CostErrorCodes.BudgetNotFound, fetched.Error.Code);
    }

    /// <summary>
    /// Approval policies are tenant data (PLT-205), so the tenant that submits a budget needs one for
    /// <c>cost.budget</c>. Created through the real approvals service, not by poking the table.
    /// </summary>
    private static async Task ProvisionBudgetPolicyAsync(BudgetScope scope)
    {
        var policy = await scope.Approvals.CreatePolicyAsync(new CreateApprovalPolicyRequest(
            Code: "budget-standard",
            RecordType: ICostBudgetPlatformGateway.RecordType,
            MinAmount: 0m,
            MaxAmount: null,
            Currency: "SAR",
            ProjectId: null,
            Trade: null,
            Priority: 10,
            EffectiveFrom: new DateOnly(2020, 1, 1),
            EffectiveTo: null,
            Steps: [new CreateApprovalStepRequest("user", [Guid.CreateVersion7()], null)]));

        Assert.True(policy.IsSuccess, $"policy: {policy.Error.Code} / {policy.Error.Message}");
    }

    private async Task<long> CountApprovalInstancesAsync(Guid budgetId)
    {
        await using var connection = new Npgsql.NpgsqlConnection(fixture.AppBuilder().ConnectionString);
        await connection.OpenAsync();

        await using (var setTenant = connection.CreateCommand())
        {
            setTenant.CommandText = "SELECT set_config('app.tenant_id', @tenant, false);";
            setTenant.Parameters.AddWithValue("tenant", _currentTenant.Value.ToString());
            await setTenant.ExecuteNonQueryAsync();
        }

        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT count(*) FROM platform.approval_instances WHERE record_id = @id;";
        command.Parameters.AddWithValue("id", budgetId);

        return Convert.ToInt64(await command.ExecuteScalarAsync(), System.Globalization.CultureInfo.InvariantCulture);
    }

    private static Guid NewProject() => Guid.CreateVersion7();

    private static BudgetLineInput Line(
        BudgetScope scope, decimal material, decimal labour, decimal subcontract, decimal equipment,
        decimal other, bool secondCostCode = false) =>
        new(scope.WorkPackageId, secondCostCode ? scope.SecondCostCodeId : scope.CostCodeId,
            material, labour, subcontract, equipment, other);

    private static string Describe<T>(Construction.Kernel.Result<T> result) =>
        result.IsSuccess ? "ok" : $"{result.Error.Code} / {result.Error.Message}";

    private async Task<BudgetScope> OpenAsync()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:Default"] = fixture.AppBuilder().ConnectionString
            })
            .Build();

        var services = new ServiceCollection();
        services.AddSingleton<IConfiguration>(configuration);
        services.AddScoped<SettableTenantContext>();
        services.AddScoped<ITenantContext>(sp => sp.GetRequiredService<SettableTenantContext>());
        services.AddScoped<ITenantSetter>(sp => sp.GetRequiredService<SettableTenantContext>());
        services.AddScoped<IUserContext, AnonymousUserContext>();
        services.AddSingleton<IClock, SystemClock>();
        services.AddLogging();
        services.AddCoreInfrastructure(configuration);
        services.AddPlatformInfrastructure(configuration);
        services.AddCostInfrastructure(configuration);

        var provider = services.BuildServiceProvider();
        var scope = provider.CreateAsyncScope();
        var tenant = TenantId.New();
        scope.ServiceProvider.GetRequiredService<ITenantSetter>().SetTenant(tenant);
        var references = await fixture.SeedCoreReferencesAsync(tenant);

        _currentTenant = tenant;

        return new BudgetScope(
            provider,
            scope,
            scope.ServiceProvider.GetRequiredService<IBudgetService>(),
            references.ProjectId,
            references.WorkPackageId,
            references.CostCodeId,
            references.SecondCostCodeId);
    }

    private sealed class AnonymousUserContext : IUserContext
    {
        public Guid? UserId => null;

        public bool IsAuthenticated => false;
    }

    private sealed class BudgetScope(
        ServiceProvider provider,
        AsyncServiceScope scope,
        IBudgetService service,
        Guid projectId,
        Guid workPackageId,
        Guid costCodeId,
        Guid secondCostCodeId) : IAsyncDisposable
    {
        public IBudgetService Service { get; } = service;

        public Guid ProjectId { get; } = projectId;

        public Guid WorkPackageId { get; } = workPackageId;

        public Guid CostCodeId { get; } = costCodeId;

        public Guid SecondCostCodeId { get; } = secondCostCodeId;

        public IApprovalService Approvals { get; } =
            scope.ServiceProvider.GetRequiredService<IApprovalService>();

        public async ValueTask DisposeAsync()
        {
            await scope.DisposeAsync();
            await provider.DisposeAsync();
        }
    }
}
