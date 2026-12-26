using System.Text.Json;
using Construction.Kernel;

namespace Construction.Platform.Core.Application.SavedViews;

public sealed record SavedViewDto(
    Guid Id,
    Guid UserId,
    string Module,
    string ViewKey,
    string Name,
    JsonElement State,
    bool IsShared,
    bool IsDefault,
    bool IsOwner,
    int RowVersion,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt);

public sealed record SavedViewListResponse(IReadOnlyList<SavedViewDto> Items);

public sealed record CreateSavedViewRequest(
    string Module,
    string ViewKey,
    string Name,
    JsonElement State,
    bool IsShared = false,
    bool IsDefault = false);

public sealed record UpdateSavedViewRequest(
    string? Name = null,
    JsonElement? State = null,
    bool? IsShared = null,
    bool? IsDefault = null);

public interface ISavedViewService
{
    Task<Result<SavedViewListResponse>> ListAsync(
        Guid tenantId,
        Guid actorId,
        string? module = null,
        string? viewKey = null,
        CancellationToken cancellationToken = default);

    Task<Result<SavedViewDto>> GetAsync(
        Guid tenantId,
        Guid actorId,
        Guid id,
        CancellationToken cancellationToken = default);

    Task<Result<SavedViewDto>> CreateAsync(
        Guid tenantId,
        Guid actorId,
        CreateSavedViewRequest request,
        CancellationToken cancellationToken = default);

    Task<Result<SavedViewDto>> UpdateAsync(
        Guid tenantId,
        Guid actorId,
        Guid id,
        UpdateSavedViewRequest request,
        int? expectedRowVersion = null,
        CancellationToken cancellationToken = default);

    Task<Result<SavedViewDto>> SetDefaultAsync(
        Guid tenantId,
        Guid actorId,
        Guid id,
        bool isDefault = true,
        CancellationToken cancellationToken = default);

    Task<Result> DeleteAsync(
        Guid tenantId,
        Guid actorId,
        Guid id,
        CancellationToken cancellationToken = default);
}
