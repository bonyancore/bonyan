using System.Globalization;
using System.Text.Json;
using Construction.Core.Contracts;
using Construction.Core.Contracts.Dtos;
using Construction.Core.Contracts.Events;
using Construction.Core.Contracts.Queries;
using Construction.Core.Core.Application.Ports;
using Construction.Core.Core.Domain.Materials;
using Construction.Core.Infrastructure.Jobs;
using Construction.Core.Infrastructure.Persistence;
using Construction.Kernel;
using Construction.Kernel.Tenancy;
using Construction.Messaging;
using Construction.Platform.Contracts;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Construction.Core.Infrastructure.Application;

/// <summary>
/// Material master (COR-108-A): categories, their specs schema, materials and aliases.
/// Create follows plan §5: category check, specs validation (BR-COR-34), MAT number (PLT-206),
/// search text, then one transaction.
/// </summary>
internal sealed partial class MaterialService(
    CoreDbContext db,
    ICorePlatformGateway platform,
    IClock clock,
    ITenantContext tenant,
    IOutbox outbox,
    IUnitConverter units,
    bool requiresReview = false,
    IEnumerable<IMaterialMergeParticipant>? participants = null,
    IServiceScopeFactory? scopeFactory = null) : IMaterialService
{
    private readonly IMaterialMergeParticipant[] _participants = participants?.ToArray() ?? [];
    // ------------------------------------------------------------ categories
    public async Task<Result<IReadOnlyList<MaterialCategorySummary>>> ListCategoriesAsync(
        bool? isActive = null, CancellationToken ct = default)
    {
        if (!tenant.HasTenant) return NoTenant<IReadOnlyList<MaterialCategorySummary>>();

        var query = db.MaterialCategories.AsNoTracking();
        if (isActive.HasValue) query = query.Where(c => c.IsActive == isActive.Value);

        var rows = await query.OrderBy(c => c.SortOrder).ThenBy(c => c.Code).ToListAsync(ct).ConfigureAwait(false);
        return Result.Success<IReadOnlyList<MaterialCategorySummary>>(rows.Select(ToSummary).ToArray());
    }

    public async Task<Result<MaterialCategorySummary>> CreateCategoryAsync(
        Guid actorId, CreateMaterialCategoryRequest request, CancellationToken ct = default)
    {
        if (actorId == Guid.Empty) return Fail<MaterialCategorySummary>("core.actor_id_invalid", "Actor ID cannot be empty.");
        if (!tenant.HasTenant) return NoTenant<MaterialCategorySummary>();
        if (string.IsNullOrWhiteSpace(request.Code))
            return Fail<MaterialCategorySummary>(CoreErrorCodes.MaterialCategoryInvalid, "Category code is required.");

        VolatilityClass volatility;
        try { volatility = MaterialEnumExtensions.ParseVolatilityClass(request.VolatilityClass?.Trim().ToLowerInvariant() ?? ""); }
        catch (ArgumentOutOfRangeException)
        {
            return Fail<MaterialCategorySummary>(CoreErrorCodes.MaterialCategoryInvalid, "Volatility class must be high, medium or low.");
        }

        var code = request.Code.Trim().ToUpperInvariant();
        if (await db.MaterialCategories.AnyAsync(c => c.Code == code, ct).ConfigureAwait(false))
            return CategoryCodeDuplicate(code);

        if (request.ParentId.HasValue
            && !await db.MaterialCategories.AnyAsync(c => c.Id == request.ParentId.Value, ct).ConfigureAwait(false))
            return Result.Failure<MaterialCategorySummary>(Error.NotFound(
                CoreErrorCodes.MaterialCategoryNotFound, "Parent category not found."));

        var refError = await ValidateReferencesAsync(request.DefaultUnitCode, null, request.DefaultCostCodeId, ct).ConfigureAwait(false);
        if (refError is not null) return Result.Failure<MaterialCategorySummary>(refError);

        await using var tx = await db.Database.BeginTransactionAsync(ct).ConfigureAwait(false);
        try
        {
            var now = clock.UtcNow.UtcDateTime;
            var category = MaterialCategory.Create(
                Guid.CreateVersion7(), tenant.Current, code, request.NameAr, request.NameEn,
                request.ValidityDays, volatility, request.SortOrder,
                request.ParentId, request.TradeId, request.DefaultCostCodeId, request.DefaultUnitCode);
            category.CreatedAt = now;
            category.CreatedBy = actorId;
            category.UpdatedAt = now;
            category.UpdatedBy = actorId;

            db.MaterialCategories.Add(category);
            await db.SaveChangesAsync(ct).ConfigureAwait(false);
            await tx.CommitAsync(ct).ConfigureAwait(false);
            return Result.Success(ToSummary(category));
        }
        catch (DomainRuleViolation ex)
        {
            await tx.RollbackAsync(ct).ConfigureAwait(false);
            return Fail<MaterialCategorySummary>(ex.Code, ex.Message);
        }
        catch (DbUpdateException ex) when (IsUniqueViolation(ex))
        {
            await tx.RollbackAsync(ct).ConfigureAwait(false);
            return CategoryCodeDuplicate(code);
        }
    }

    public async Task<Result<MaterialCategorySummary>> UpdateCategoryAsync(
        Guid id, Guid actorId, UpdateMaterialCategoryRequest request,
        uint? expectedRowVersion = null, CancellationToken ct = default)
    {
        if (!tenant.HasTenant) return NoTenant<MaterialCategorySummary>();

        var refError = await ValidateReferencesAsync(request.DefaultUnitCode, null, request.DefaultCostCodeId, ct).ConfigureAwait(false);
        if (refError is not null) return Result.Failure<MaterialCategorySummary>(refError);

        await using var tx = await db.Database.BeginTransactionAsync(ct).ConfigureAwait(false);
        var category = await db.MaterialCategories.SingleOrDefaultAsync(c => c.Id == id, ct).ConfigureAwait(false);
        if (category is null) return CategoryNotFound();
        if (VersionMismatch(category.RowVersion, expectedRowVersion, out var mismatch))
        {
            await tx.RollbackAsync(ct).ConfigureAwait(false);
            return Result.Failure<MaterialCategorySummary>(mismatch);
        }

        try
        {
            category.UpdateDetails(request.NameAr, request.NameEn, request.ValidityDays, request.SortOrder,
                request.DefaultCostCodeId, request.DefaultUnitCode);
            category.UpdatedAt = clock.UtcNow.UtcDateTime;
            category.UpdatedBy = actorId;
            await db.SaveChangesAsync(ct).ConfigureAwait(false);
            await tx.CommitAsync(ct).ConfigureAwait(false);
            return Result.Success(ToSummary(category));
        }
        catch (DomainRuleViolation ex)
        {
            await tx.RollbackAsync(ct).ConfigureAwait(false);
            return Fail<MaterialCategorySummary>(ex.Code, ex.Message);
        }
        catch (DbUpdateConcurrencyException)
        {
            await tx.RollbackAsync(ct).ConfigureAwait(false);
            return Result.Failure<MaterialCategorySummary>(ConcurrencyError());
        }
    }

    public Task<Result<MaterialCategorySummary>> DeactivateCategoryAsync(
        Guid id, uint? expectedRowVersion = null, CancellationToken ct = default) =>
        SetCategoryActiveAsync(id, false, expectedRowVersion, ct);

    public Task<Result<MaterialCategorySummary>> ReactivateCategoryAsync(
        Guid id, uint? expectedRowVersion = null, CancellationToken ct = default) =>
        SetCategoryActiveAsync(id, true, expectedRowVersion, ct);

    private async Task<Result<MaterialCategorySummary>> SetCategoryActiveAsync(
        Guid id, bool isActive, uint? expectedRowVersion, CancellationToken ct)
    {
        if (!tenant.HasTenant) return NoTenant<MaterialCategorySummary>();

        await using var tx = await db.Database.BeginTransactionAsync(ct).ConfigureAwait(false);
        var category = await db.MaterialCategories.SingleOrDefaultAsync(c => c.Id == id, ct).ConfigureAwait(false);
        if (category is null) return CategoryNotFound();
        if (VersionMismatch(category.RowVersion, expectedRowVersion, out var mismatch))
        {
            await tx.RollbackAsync(ct).ConfigureAwait(false);
            return Result.Failure<MaterialCategorySummary>(mismatch);
        }

        try
        {
            if (isActive) category.Reactivate(); else category.Deactivate();
            category.UpdatedAt = clock.UtcNow.UtcDateTime;
            await db.SaveChangesAsync(ct).ConfigureAwait(false);
            await tx.CommitAsync(ct).ConfigureAwait(false);
            return Result.Success(ToSummary(category));
        }
        catch (DbUpdateConcurrencyException)
        {
            await tx.RollbackAsync(ct).ConfigureAwait(false);
            return Result.Failure<MaterialCategorySummary>(ConcurrencyError());
        }
    }

    // ------------------------------------------------------------ attributes
    public async Task<Result<IReadOnlyList<CategoryAttributeSummary>>> ListAttributesAsync(
        Guid categoryId, CancellationToken ct = default)
    {
        if (!tenant.HasTenant) return NoTenant<IReadOnlyList<CategoryAttributeSummary>>();
        if (!await db.MaterialCategories.AnyAsync(c => c.Id == categoryId, ct).ConfigureAwait(false))
            return Result.Failure<IReadOnlyList<CategoryAttributeSummary>>(Error.NotFound(
                CoreErrorCodes.MaterialCategoryNotFound, "Material category not found."));

        var rows = await db.MaterialCategoryAttributes.AsNoTracking()
            .Where(a => a.CategoryId == categoryId)
            .OrderBy(a => a.SortOrder).ThenBy(a => a.AttrKey)
            .ToListAsync(ct).ConfigureAwait(false);
        return Result.Success<IReadOnlyList<CategoryAttributeSummary>>(rows.Select(ToSummary).ToArray());
    }

    public async Task<Result<CategoryAttributeSummary>> AddAttributeAsync(
        Guid categoryId, Guid actorId, CreateCategoryAttributeRequest request, CancellationToken ct = default)
    {
        if (!tenant.HasTenant) return NoTenant<CategoryAttributeSummary>();
        if (!await db.MaterialCategories.AnyAsync(c => c.Id == categoryId, ct).ConfigureAwait(false))
            return Result.Failure<CategoryAttributeSummary>(Error.NotFound(
                CoreErrorCodes.MaterialCategoryNotFound, "Material category not found."));

        AttributeDataType dataType;
        try { dataType = MaterialEnumExtensions.ParseAttributeDataType(request.DataType?.Trim().ToLowerInvariant() ?? ""); }
        catch (ArgumentOutOfRangeException)
        {
            return Fail<CategoryAttributeSummary>(CoreErrorCodes.MaterialAttributeInvalid, "Data type must be text, number, enum or bool.");
        }

        var key = request.AttrKey?.Trim() ?? "";
        if (await db.MaterialCategoryAttributes.AnyAsync(a => a.CategoryId == categoryId && a.AttrKey == key, ct).ConfigureAwait(false))
            return AttributeDuplicate(key);

        var refError = await ValidateReferencesAsync(request.UnitCode, null, null, ct).ConfigureAwait(false);
        if (refError is not null) return Result.Failure<CategoryAttributeSummary>(refError);

        await using var tx = await db.Database.BeginTransactionAsync(ct).ConfigureAwait(false);
        try
        {
            var now = clock.UtcNow.UtcDateTime;
            var attribute = CategoryAttributeDefinition.Create(
                Guid.CreateVersion7(), tenant.Current, categoryId, key, request.NameAr, request.NameEn,
                dataType, request.IsRequired, request.IsMatchingKey, request.SortOrder,
                request.UnitCode, request.EnumValues);
            attribute.CreatedAt = now;
            attribute.CreatedBy = actorId;
            attribute.UpdatedAt = now;
            attribute.UpdatedBy = actorId;

            db.MaterialCategoryAttributes.Add(attribute);
            await db.SaveChangesAsync(ct).ConfigureAwait(false);
            await tx.CommitAsync(ct).ConfigureAwait(false);
            return Result.Success(ToSummary(attribute));
        }
        catch (DomainRuleViolation ex)
        {
            await tx.RollbackAsync(ct).ConfigureAwait(false);
            return Fail<CategoryAttributeSummary>(ex.Code, ex.Message);
        }
        catch (DbUpdateException ex) when (IsUniqueViolation(ex))
        {
            await tx.RollbackAsync(ct).ConfigureAwait(false);
            return AttributeDuplicate(key);
        }
    }

    public async Task<Result<CategoryAttributeSummary>> UpdateAttributeAsync(
        Guid categoryId, Guid attributeId, Guid actorId, UpdateCategoryAttributeRequest request,
        CancellationToken ct = default)
    {
        if (!tenant.HasTenant) return NoTenant<CategoryAttributeSummary>();

        var refError = await ValidateReferencesAsync(request.UnitCode, null, null, ct).ConfigureAwait(false);
        if (refError is not null) return Result.Failure<CategoryAttributeSummary>(refError);

        await using var tx = await db.Database.BeginTransactionAsync(ct).ConfigureAwait(false);
        var attribute = await db.MaterialCategoryAttributes
            .SingleOrDefaultAsync(a => a.Id == attributeId && a.CategoryId == categoryId, ct).ConfigureAwait(false);
        if (attribute is null)
            return Result.Failure<CategoryAttributeSummary>(Error.NotFound(
                CoreErrorCodes.MaterialAttributeNotFound, "Category attribute not found."));

        try
        {
            attribute.Update(request.NameAr, request.NameEn, request.IsRequired, request.IsMatchingKey,
                request.SortOrder, request.UnitCode, request.EnumValues);
            attribute.UpdatedAt = clock.UtcNow.UtcDateTime;
            attribute.UpdatedBy = actorId;
            await db.SaveChangesAsync(ct).ConfigureAwait(false);
            await tx.CommitAsync(ct).ConfigureAwait(false);
            return Result.Success(ToSummary(attribute));
        }
        catch (DomainRuleViolation ex)
        {
            await tx.RollbackAsync(ct).ConfigureAwait(false);
            return Fail<CategoryAttributeSummary>(ex.Code, ex.Message);
        }
    }

    // ------------------------------------------------------------- materials
    public async Task<Result<IReadOnlyList<MaterialSummary>>> ListAsync(
        Guid? categoryId = null, string? status = null, string? q = null, CancellationToken ct = default)
    {
        if (!tenant.HasTenant) return NoTenant<IReadOnlyList<MaterialSummary>>();

        var query = db.Materials.AsNoTracking().AsQueryable();
        if (categoryId.HasValue) query = query.Where(m => m.CategoryId == categoryId.Value);

        if (!string.IsNullOrWhiteSpace(status))
        {
            MaterialStatus parsed;
            try { parsed = MaterialEnumExtensions.ParseMaterialStatus(status.Trim().ToLowerInvariant()); }
            catch (ArgumentOutOfRangeException)
            {
                return Fail<IReadOnlyList<MaterialSummary>>("core.material_status_invalid", "Unknown material status.");
            }

            query = query.Where(m => m.Status == parsed);
        }

        if (!string.IsNullOrWhiteSpace(q))
        {
            var term = MaterialNormalization.Normalize(q);
            var raw = q.Trim();
            query = query.Where(m => m.SearchText.Contains(term) || m.Code.Contains(raw));
        }

        var rows = await query
            .Join(db.MaterialCategories.AsNoTracking(), m => m.CategoryId, c => c.Id,
                (m, c) => new { Material = m, c.ValidityDays })
            .OrderBy(x => x.Material.Code)
            .Take(200)
            .ToListAsync(ct).ConfigureAwait(false);

        return Result.Success<IReadOnlyList<MaterialSummary>>(rows
            .Select(x => ToSummary(x.Material, x.Material.ValidityDaysOverride ?? x.ValidityDays))
            .ToArray());
    }

    public async Task<Result<MaterialDetail>> GetAsync(Guid id, CancellationToken ct = default)
    {
        if (!tenant.HasTenant) return NoTenant<MaterialDetail>();
        return await LoadDetailAsync(id, ct).ConfigureAwait(false);
    }

    public async Task<Result<MaterialDetail>> CreateAsync(
        Guid actorId, CreateMaterialRequest request, bool creatorCanApprove = false,
        CancellationToken ct = default)
    {
        if (actorId == Guid.Empty) return Fail<MaterialDetail>("core.actor_id_invalid", "Actor ID cannot be empty.");
        if (!tenant.HasTenant) return NoTenant<MaterialDetail>();
        if (string.IsNullOrWhiteSpace(request.NameAr) || string.IsNullOrWhiteSpace(request.NameEn))
            return Fail<MaterialDetail>(CoreErrorCodes.MaterialNameRequired, "Arabic and English names are required.");
        if (string.IsNullOrWhiteSpace(request.BaseUnitCode))
            return Fail<MaterialDetail>(CoreErrorCodes.UnitCodeRequired, "Base unit is required.");
        if (request.ValidityDaysOverride is < 1)
            return Fail<MaterialDetail>(CoreErrorCodes.MaterialValidityInvalid, "Validity days must be at least 1.");

        // 1. the category must exist and be active
        var category = await db.MaterialCategories.AsNoTracking()
            .SingleOrDefaultAsync(c => c.Id == request.CategoryId, ct).ConfigureAwait(false);
        if (category is null)
            return Result.Failure<MaterialDetail>(Error.NotFound(
                CoreErrorCodes.MaterialCategoryNotFound, "Material category not found."));
        if (!category.IsActive)
            return Fail<MaterialDetail>(CoreErrorCodes.MaterialCategoryInactive, "Material category is not active.");

        var refError = await ValidateReferencesAsync(
            request.BaseUnitCode, request.DefaultPurchaseUnitCode, request.DefaultCostCodeId, ct).ConfigureAwait(false);
        if (refError is not null) return Result.Failure<MaterialDetail>(refError);

        // 2. specs (BR-COR-34)
        var attributes = await db.MaterialCategoryAttributes.AsNoTracking()
            .Where(a => a.CategoryId == category.Id).ToListAsync(ct).ConfigureAwait(false);
        var specsError = ValidateSpecs(request.Specs, attributes);
        if (specsError is not null) return Result.Failure<MaterialDetail>(specsError);

        // 4. search text
        var searchText = MaterialNormalization.BuildSearchText(
            request.NameAr, request.NameEn, request.SpecTextAr, request.SpecTextEn);

        await using var tx = await db.Database.BeginTransactionAsync(ct).ConfigureAwait(false);
        try
        {
            var id = Guid.CreateVersion7();
            // 3. code from PLT-206 series MAT
            var code = await platform.AllocateMaterialNumberAsync(
                db.Database.GetDbConnection(), tx.GetDbTransaction(), id, ct).ConfigureAwait(false);

            // 5. Material.Create
            var now = clock.UtcNow.UtcDateTime;
            var effectiveRequiresReview = await db.CompanySettings
                .AsNoTracking()
                .Select(s => (bool?)s.MaterialReviewRequired)
                .FirstOrDefaultAsync(ct)
                .ConfigureAwait(false) ?? requiresReview;

            var material = Material.Create(
                id, tenant.Current, code, category.Id, request.NameAr, request.NameEn,
                request.BaseUnitCode, searchText, effectiveRequiresReview && !creatorCanApprove,
                request.SpecTextAr, request.SpecTextEn, request.StandardRef, request.Specs,
                request.DefaultPurchaseUnitCode, null, request.DefaultCostCodeId, request.ValidityDaysOverride);
            material.CreatedAt = now;
            material.CreatedBy = actorId;
            material.UpdatedAt = now;
            material.UpdatedBy = actorId;

            // 6. tx -> Add -> SaveChanges -> Commit
            db.Materials.Add(material);
            outbox.Publish(new MaterialCreatedV1(
                material.Id, material.Code, material.NameAr, material.CategoryId, material.BaseUnitCode,
                material.Status.ToDbValue(), material.ValidityDaysOverride ?? category.ValidityDays), actorId: actorId);
            await db.SaveChangesAsync(ct).ConfigureAwait(false);
            var warnings = await FindSimilarAsync(material.Id, material.SearchText, ct).ConfigureAwait(false);
            await tx.CommitAsync(ct).ConfigureAwait(false);

            if (scopeFactory is not null && material.Status == MaterialStatus.PendingReview)
            {
                await using var scope = scopeFactory.CreateAsyncScope();
                var logger = scope.ServiceProvider.GetRequiredService<ILogger<MaterialService>>();
                await CoreJobSupport.NotifyPermissionHoldersAsync(
                    scopeFactory,
                    scope.ServiceProvider,
                    tenant.Current,
                    CorePermissions.MaterialApprove,
                    "COR_MATERIAL_PENDING_REVIEW",
                    $"material_review:{material.Id:N}",
                    $"/core/materials/{material.Id}",
                    "material",
                    material.Id,
                    new Dictionary<string, object?> { ["material"] = material.NameAr },
                    logger,
                    ct).ConfigureAwait(false);
            }

            return Result.Success(ToDetail(material, category.ValidityDays, [], [], warnings));
        }
        catch (DomainRuleViolation ex)
        {
            await tx.RollbackAsync(ct).ConfigureAwait(false);
            return Fail<MaterialDetail>(ex.Code, ex.Message);
        }
        catch (DbUpdateException ex) when (IsUniqueViolation(ex))
        {
            await tx.RollbackAsync(ct).ConfigureAwait(false);
            return Result.Failure<MaterialDetail>(Error.Conflict(
                CoreErrorCodes.MaterialCodeDuplicate, "A material with this code already exists."));
        }
    }

    public Task<Result<MaterialDetail>> ApproveAsync(Guid id, CancellationToken ct = default) =>
        TransitionAsync(id, m => m.Approve(), ct);

    public Task<Result<MaterialDetail>> DeactivateAsync(Guid id, CancellationToken ct = default) =>
        TransitionAsync(id, m => m.Deactivate(), ct);

    public Task<Result<MaterialDetail>> ReactivateAsync(Guid id, CancellationToken ct = default) =>
        TransitionAsync(id, m => m.Reactivate(), ct);

    private async Task<Result<MaterialDetail>> TransitionAsync(Guid id, Action<Material> apply, CancellationToken ct)
    {
        if (!tenant.HasTenant) return NoTenant<MaterialDetail>();

        await using var tx = await db.Database.BeginTransactionAsync(ct).ConfigureAwait(false);
        var material = await db.Materials.SingleOrDefaultAsync(m => m.Id == id, ct).ConfigureAwait(false);
        if (material is null) return MaterialNotFound<MaterialDetail>();

        try
        {
            apply(material);
            material.UpdatedAt = clock.UtcNow.UtcDateTime;
            await PublishUpdatedAsync(material, ["status"], null, ct).ConfigureAwait(false);
            await db.SaveChangesAsync(ct).ConfigureAwait(false);
            await tx.CommitAsync(ct).ConfigureAwait(false);
        }
        catch (DomainRuleViolation ex)
        {
            await tx.RollbackAsync(ct).ConfigureAwait(false);
            return Fail<MaterialDetail>(ex.Code, ex.Message);
        }
        catch (DbUpdateConcurrencyException)
        {
            await tx.RollbackAsync(ct).ConfigureAwait(false);
            return Result.Failure<MaterialDetail>(ConcurrencyError());
        }

        db.ChangeTracker.Clear();
        return await LoadDetailAsync(id, ct).ConfigureAwait(false);
    }

    // --------------------------------------------------------------- aliases
    // 1. normalise  2. duplicate check (BR-COR-35) -> core.alias_conflict  3. MaterialAlias.Create -> Add -> SaveChanges
    public async Task<Result<AliasSummary>> AddAliasAsync(
        Guid materialId, Guid actorId, AddAliasRequest request, CancellationToken ct = default)
    {
        if (!tenant.HasTenant) return NoTenant<AliasSummary>();

        var normalized = MaterialNormalization.Normalize(request.AliasText);
        if (normalized.Length == 0)
            return Fail<AliasSummary>(CoreErrorCodes.MaterialAliasInvalid, "Alias text is required.");

        var supplierId = request.SupplierPartyId == Guid.Empty ? null : request.SupplierPartyId;
        if (supplierId.HasValue && !await db.Parties.AnyAsync(p => p.Id == supplierId.Value, ct).ConfigureAwait(false))
            return Result.Failure<AliasSummary>(Error.NotFound(CoreErrorCodes.PartyNotFound, "Supplier party not found."));

        if (!await db.Materials.AnyAsync(m => m.Id == materialId, ct).ConfigureAwait(false))
            return MaterialNotFound<AliasSummary>();

        if (await db.MaterialAliases.AnyAsync(a => a.NormalizedAlias == normalized && a.SupplierPartyId == supplierId, ct)
                .ConfigureAwait(false))
            return AliasConflict();

        await using var tx = await db.Database.BeginTransactionAsync(ct).ConfigureAwait(false);
        try
        {
            var now = clock.UtcNow.UtcDateTime;
            var alias = MaterialAlias.Create(Guid.CreateVersion7(), tenant.Current, materialId,
                request.AliasText, normalized, supplierId, request.Language, request.AliasKind);
            alias.CreatedAt = now;
            alias.CreatedBy = actorId;
            alias.UpdatedAt = now;
            alias.UpdatedBy = actorId;

            db.MaterialAliases.Add(alias);
            await db.SaveChangesAsync(ct).ConfigureAwait(false);
            await tx.CommitAsync(ct).ConfigureAwait(false);
            return Result.Success(new AliasSummary(
                alias.Id, alias.AliasText, alias.SupplierPartyId, alias.Language, alias.AliasKind));
        }
        catch (DomainRuleViolation ex)
        {
            await tx.RollbackAsync(ct).ConfigureAwait(false);
            return Fail<AliasSummary>(ex.Code, ex.Message);
        }
        catch (DbUpdateException ex) when (IsUniqueViolation(ex))
        {
            await tx.RollbackAsync(ct).ConfigureAwait(false);
            return AliasConflict();
        }
    }

    public async Task<Result<bool>> DeleteAliasAsync(Guid materialId, Guid aliasId, CancellationToken ct = default)
    {
        if (!tenant.HasTenant) return NoTenant<bool>();

        await using var tx = await db.Database.BeginTransactionAsync(ct).ConfigureAwait(false);
        var alias = await db.MaterialAliases
            .SingleOrDefaultAsync(a => a.Id == aliasId && a.MaterialId == materialId, ct).ConfigureAwait(false);
        if (alias is null)
            return Result.Failure<bool>(Error.NotFound(CoreErrorCodes.AliasNotFound, "Alias not found."));

        db.MaterialAliases.Remove(alias);
        await db.SaveChangesAsync(ct).ConfigureAwait(false);
        await tx.CommitAsync(ct).ConfigureAwait(false);
        return Result.Success(true);
    }

    // --------------------------------------------------------------- helpers
    private async Task<Result<MaterialDetail>> LoadDetailAsync(Guid id, CancellationToken ct)
    {
        var material = await db.Materials.AsNoTracking().SingleOrDefaultAsync(m => m.Id == id, ct).ConfigureAwait(false);
        if (material is null) return MaterialNotFound<MaterialDetail>();

        var categoryValidity = await db.MaterialCategories.AsNoTracking()
            .Where(c => c.Id == material.CategoryId).Select(c => c.ValidityDays).SingleAsync(ct).ConfigureAwait(false);
        var aliases = await db.MaterialAliases.AsNoTracking()
            .Where(a => a.MaterialId == id).OrderBy(a => a.AliasText)
            .Select(a => new AliasSummary(a.Id, a.AliasText, a.SupplierPartyId, a.Language, a.AliasKind))
            .ToListAsync(ct).ConfigureAwait(false);
        var alternatives = await db.MaterialAlternatives.AsNoTracking()
            .Where(a => a.MaterialId == id || a.AlternativeMaterialId == id)
            .Select(a => new AlternativeSummary(
                a.Id, a.MaterialId == id ? a.AlternativeMaterialId : a.MaterialId, a.Note))
            .ToListAsync(ct).ConfigureAwait(false);

        return Result.Success(ToDetail(material, categoryValidity, aliases, alternatives));
    }

    /// <summary>Checks that referenced units / cost code exist (and units are active).</summary>
    private async Task<Error?> ValidateReferencesAsync(
        string? unitCode, string? secondUnitCode, Guid? costCodeId, CancellationToken ct)
    {
        foreach (var code in new[] { unitCode, secondUnitCode })
        {
            if (string.IsNullOrWhiteSpace(code)) continue;
            var normalized = code.Trim().ToLowerInvariant();
            if (!await db.Units.AnyAsync(u => u.Code == normalized && u.IsActive, ct).ConfigureAwait(false))
                return Error.Validation(CoreErrorCodes.UnitNotFound, $"Unit '{code}' does not exist or is inactive.");
        }

        if (costCodeId.HasValue && costCodeId.Value != Guid.Empty
            && !await db.CostCodes.AnyAsync(c => c.Id == costCodeId.Value, ct).ConfigureAwait(false))
            return Error.Validation(CoreErrorCodes.CostCodeNotFound, "Cost code not found.");

        return null;
    }

    /// <summary>BR-COR-34: required attributes must be present, and present values must match their data type.</summary>
    internal static Error? ValidateSpecs(JsonDocument? specs, IReadOnlyList<CategoryAttributeDefinition> attributes)
    {
        // A JSON null deserialises to a JsonDocument of kind Null; treat it as "no specs".
        if (specs is not null && specs.RootElement.ValueKind == JsonValueKind.Null)
            specs = null;

        if (specs is not null && specs.RootElement.ValueKind != JsonValueKind.Object)
            return Error.Validation(CoreErrorCodes.MaterialSpecsInvalid, "Specs must be a JSON object.");

        if (specs is not null)
        {
            var known = attributes.Select(a => a.AttrKey).ToHashSet(StringComparer.Ordinal);
            var unknown = specs.RootElement.EnumerateObject()
                .Select(p => p.Name)
                .Where(name => !known.Contains(name))
                .ToList();
            if (unknown.Count > 0)
            {
                return Error.Validation(CoreErrorCodes.MaterialSpecsInvalid,
                    $"Unknown spec key(s): {string.Join(", ", unknown)}.");
            }
        }

        foreach (var attribute in attributes)
        {
            JsonElement value = default;
            var present = specs is not null
                && specs.RootElement.TryGetProperty(attribute.AttrKey, out value)
                && value.ValueKind is not (JsonValueKind.Null or JsonValueKind.Undefined);

            if (!present)
            {
                if (attribute.IsRequired)
                    return Error.Validation(CoreErrorCodes.MaterialSpecsInvalid,
                        $"Required spec '{attribute.AttrKey}' is missing.");
                continue;
            }

            var valid = attribute.DataType switch
            {
                AttributeDataType.Text => value.ValueKind == JsonValueKind.String,
                AttributeDataType.Number => value.ValueKind == JsonValueKind.Number,
                AttributeDataType.Bool => value.ValueKind is JsonValueKind.True or JsonValueKind.False,
                AttributeDataType.Enum => value.ValueKind == JsonValueKind.String && EnumContains(attribute.EnumValues, value.GetString()),
                _ => false
            };

            if (!valid)
                return Error.Validation(CoreErrorCodes.MaterialSpecsInvalid,
                    $"Spec '{attribute.AttrKey}' does not match data type '{attribute.DataType.ToDbValue()}'.");
        }

        return null;
    }

    private static bool EnumContains(JsonDocument? allowed, string? value)
    {
        if (allowed is null || value is null || allowed.RootElement.ValueKind != JsonValueKind.Array) return false;
        foreach (var entry in allowed.RootElement.EnumerateArray())
        {
            if (entry.ValueKind == JsonValueKind.Object
                && entry.TryGetProperty("value", out var v)
                && v.ValueKind == JsonValueKind.String
                && string.Equals(v.GetString(), value, StringComparison.Ordinal))
                return true;
        }

        return false;
    }

    private static bool IsUniqueViolation(DbUpdateException ex) =>
        ex.InnerException is Npgsql.PostgresException { SqlState: "23505" };

    private static bool VersionMismatch(uint current, uint? expected, out Error error)
    {
        if (expected.HasValue && current != expected.Value)
        {
            error = Error.PreconditionFailed(
                "concurrency.precondition_failed",
                string.Create(CultureInfo.InvariantCulture,
                    $"The resource current version ({current}) does not match the supplied If-Match precondition."));
            return true;
        }

        error = default!;
        return false;
    }

    private static Error ConcurrencyError() => Error.PreconditionFailed(
        "concurrency.precondition_failed",
        "The resource was modified concurrently. Refresh and retry with the latest ETag.");

    private static Result<T> Fail<T>(string code, string message) => Result.Failure<T>(Error.Validation(code, message));

    private static Result<T> NoTenant<T>() => Result.Failure<T>(Error.Forbidden(
        "platform.tenant_context_required", "An active tenant is required."));

    private static Result<MaterialCategorySummary> CategoryNotFound() => Result.Failure<MaterialCategorySummary>(
        Error.NotFound(CoreErrorCodes.MaterialCategoryNotFound, "Material category not found."));

    private static Result<MaterialCategorySummary> CategoryCodeDuplicate(string code) =>
        Result.Failure<MaterialCategorySummary>(Error.Conflict(
            CoreErrorCodes.MaterialCategoryCodeDuplicate, $"Material category '{code}' already exists."));

    private static Result<CategoryAttributeSummary> AttributeDuplicate(string key) =>
        Result.Failure<CategoryAttributeSummary>(Error.Conflict(
            CoreErrorCodes.MaterialAttributeDuplicate, $"Attribute '{key}' already exists on this category."));

    private static Result<AliasSummary> AliasConflict() => Result.Failure<AliasSummary>(Error.Conflict(
        CoreErrorCodes.AliasConflict, "This alias is already registered for the same supplier scope."));

    private static Result<T> MaterialNotFound<T>() => Result.Failure<T>(Error.NotFound(
        CoreErrorCodes.MaterialNotFound, "Material not found."));

    private static MaterialCategorySummary ToSummary(MaterialCategory c) => new(
        c.Id, c.Code, c.ParentId, c.NameAr, c.NameEn, c.ValidityDays, c.VolatilityClass.ToDbValue(),
        c.SortOrder, c.DefaultCostCodeId, c.DefaultUnitCode, c.IsActive, c.IsCustomized, c.RowVersion);

    private static CategoryAttributeSummary ToSummary(CategoryAttributeDefinition a) => new(
        a.Id, a.CategoryId, a.AttrKey, a.NameAr, a.NameEn, a.DataType.ToDbValue(), a.UnitCode,
        a.EnumValues, a.IsRequired, a.IsMatchingKey, a.SortOrder);

    private static MaterialSummary ToSummary(Material m, int validityDays) => new(
        m.Id, m.Code, m.CategoryId, m.NameAr, m.NameEn, m.BaseUnitCode, m.DefaultPurchaseUnitCode,
        m.Status.ToDbValue(), validityDays, m.IsStandard, m.RowVersion);

    private static MaterialDetail ToDetail(
        Material m, int categoryValidityDays, List<AliasSummary> aliases,
        List<AlternativeSummary> alternatives, List<MaterialWarning>? warnings = null) => new(
        m.Id, m.Code, m.CategoryId, m.NameAr, m.NameEn, m.SpecTextAr, m.SpecTextEn, m.StandardRef,
        m.Specs, m.BaseUnitCode, m.DefaultPurchaseUnitCode, m.DefaultCostCodeId,
        m.ValidityDaysOverride ?? categoryValidityDays,
        m.Status.ToDbValue(), m.IsStandard, m.IsCustomized, m.RowVersion, aliases,
        alternatives, m.MergedIntoId, warnings);
}
