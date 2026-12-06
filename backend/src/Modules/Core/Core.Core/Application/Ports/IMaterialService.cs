using Construction.Core.Contracts.Dtos;
using Construction.Kernel;

namespace Construction.Core.Core.Application.Ports;

public interface IMaterialService
{
    // Categories
    Task<Result<IReadOnlyList<MaterialCategorySummary>>> ListCategoriesAsync(
        bool? isActive = null, CancellationToken ct = default);

    Task<Result<MaterialCategorySummary>> CreateCategoryAsync(
        Guid actorId, CreateMaterialCategoryRequest request, CancellationToken ct = default);

    Task<Result<MaterialCategorySummary>> UpdateCategoryAsync(
        Guid id, Guid actorId, UpdateMaterialCategoryRequest request,
        uint? expectedRowVersion = null, CancellationToken ct = default);

    Task<Result<MaterialCategorySummary>> DeactivateCategoryAsync(
        Guid id, uint? expectedRowVersion = null, CancellationToken ct = default);

    Task<Result<MaterialCategorySummary>> ReactivateCategoryAsync(
        Guid id, uint? expectedRowVersion = null, CancellationToken ct = default);

    // Category attributes (specs schema)
    Task<Result<IReadOnlyList<CategoryAttributeSummary>>> ListAttributesAsync(
        Guid categoryId, CancellationToken ct = default);

    Task<Result<CategoryAttributeSummary>> AddAttributeAsync(
        Guid categoryId, Guid actorId, CreateCategoryAttributeRequest request, CancellationToken ct = default);

    Task<Result<CategoryAttributeSummary>> UpdateAttributeAsync(
        Guid categoryId, Guid attributeId, Guid actorId, UpdateCategoryAttributeRequest request,
        CancellationToken ct = default);

    // Materials
    Task<Result<IReadOnlyList<MaterialSummary>>> ListAsync(
        Guid? categoryId = null, string? status = null, string? q = null,
        CancellationToken ct = default);

    Task<Result<MaterialDetail>> GetAsync(Guid id, CancellationToken ct = default);

    Task<Result<MaterialDetail>> CreateAsync(
        Guid actorId, CreateMaterialRequest request, CancellationToken ct = default);

    Task<Result<MaterialDetail>> ApproveAsync(Guid id, CancellationToken ct = default);

    Task<Result<MaterialDetail>> DeactivateAsync(Guid id, CancellationToken ct = default);

    Task<Result<MaterialDetail>> ReactivateAsync(Guid id, CancellationToken ct = default);

    // Aliases
    Task<Result<AliasSummary>> AddAliasAsync(
        Guid materialId, Guid actorId, AddAliasRequest request, CancellationToken ct = default);

    Task<Result<bool>> DeleteAliasAsync(Guid materialId, Guid aliasId, CancellationToken ct = default);
}
