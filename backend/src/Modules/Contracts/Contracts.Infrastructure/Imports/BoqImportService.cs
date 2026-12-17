using System.Text.Json;
using System.Text.Json.Nodes;
using Construction.Contracts.Contracts;
using Construction.Contracts.Contracts.Dtos;
using Construction.Contracts.Core.Application;
using Construction.Contracts.Core.Domain;
using Construction.Contracts.Infrastructure.Persistence;
using Construction.Core.Contracts.Queries;
using Construction.Kernel;
using Construction.Kernel.Tenancy;
using Construction.Platform.Contracts;
using Construction.Platform.Contracts.Identity;
using Microsoft.EntityFrameworkCore;

namespace Construction.Contracts.Infrastructure.Imports;

public sealed class BoqImportService(
    ContractsDbContext db,
    ITenantContext tenantContext,
    IImportService importService,
    IWorkPackageDirectory workPackageDirectory,
    IProjectVisibilityService projectVisibility) : IBoqImportService
{
    private static readonly HashSet<string> MonetaryKeys = new(StringComparer.OrdinalIgnoreCase)
    {
        "rate",
        "unitRate",
        "unit_rate",
        "originalRate",
        "original_rate",
        "currentRate",
        "current_rate",
        "amount",
        "originalAmount",
        "original_amount",
        "currentAmount",
        "current_amount",
        "totalAmount",
        "total_amount",
        "total",
        "price",
        "unitPrice",
        "unit_price",
        "السعر",
        "سعر الوحدة",
        "المبلغ",
        "القيمة"
    };

    public async Task<Result<ImportBatchDto>> UploadAsync(
        Guid contractId,
        Guid actorId,
        string fileName,
        string contentType,
        Stream content,
        CancellationToken ct = default)
    {
        var contract = await db.Contracts
            .AsNoTracking()
            .FirstOrDefaultAsync(c => c.Id == contractId, ct)
            .ConfigureAwait(false);

        if (contract is null)
        {
            return Result.Failure<ImportBatchDto>(Error.NotFound(
                ContractsErrorCodes.ContractNotFound,
                ContractsErrorCodes.English(ContractsErrorCodes.ContractNotFound)));
        }

        if (!await CanAccessProjectAsync(actorId, contract.ProjectId, ct).ConfigureAwait(false))
        {
            return Result.Failure<ImportBatchDto>(ForbiddenProject());
        }

        if (contract.Status != ContractStatus.Draft)
        {
            return Result.Failure<ImportBatchDto>(Error.Conflict(
                ContractsErrorCodes.BoqLocked,
                ContractsErrorCodes.English(ContractsErrorCodes.BoqLocked)));
        }

        var optionsJson = JsonSerializer.Serialize(new Dictionary<string, string>(StringComparer.Ordinal)
        {
            [BoqImportHandler.ContractIdOption] = contractId.ToString("D")
        });

        var req = new CreateImportRequest(
            BoqImportHandler.TypeCode,
            contract.ProjectId,
            Mode: "skip_errors",
            SourceLabel: fileName,
            OptionsJson: optionsJson);

        return await importService
            .CreateAsync(req, content, fileName, contentType, actorId, ct)
            .ConfigureAwait(false);
    }

    public async Task<Result<ImportPreviewDto>> PreviewAsync(
        Guid actorId,
        Guid contractId,
        Guid batchId,
        bool includeAmounts,
        CancellationToken ct = default)
    {
        var contract = await db.Contracts
            .AsNoTracking()
            .Select(c => new { c.Id, c.ProjectId })
            .FirstOrDefaultAsync(c => c.Id == contractId, ct)
            .ConfigureAwait(false);

        if (contract is null)
        {
            return Result.Failure<ImportPreviewDto>(Error.NotFound(
                ContractsErrorCodes.ContractNotFound,
                ContractsErrorCodes.English(ContractsErrorCodes.ContractNotFound)));
        }

        if (!await CanAccessProjectAsync(actorId, contract.ProjectId, ct).ConfigureAwait(false))
        {
            return Result.Failure<ImportPreviewDto>(ForbiddenProject());
        }

        var batch = await importService.GetAsync(batchId, ct).ConfigureAwait(false);
        if (!BatchBelongsToContract(batch, contractId, contract.ProjectId))
        {
            return Result.Failure<ImportPreviewDto>(BatchNotFound());
        }

        var preview = await importService.GetPreviewAsync(batchId, take: 200, ct).ConfigureAwait(false);
        if (preview is null || !BatchBelongsToContract(preview.Batch, contractId, contract.ProjectId))
        {
            return Result.Failure<ImportPreviewDto>(BatchNotFound());
        }

        if (!includeAmounts)
        {
            preview = RedactPreviewMonetaryFields(preview);
        }

        return Result.Success(preview);
    }

    public async Task<Result<BoqImportCommitSummaryDto>> CommitAsync(
        Guid contractId,
        Guid batchId,
        Guid actorId,
        CommitBoqImportRequest? request,
        bool includeAmounts,
        CancellationToken ct = default)
    {
        var contract = await db.Contracts
            .FirstOrDefaultAsync(c => c.Id == contractId, ct)
            .ConfigureAwait(false);

        if (contract is null)
        {
            return Result.Failure<BoqImportCommitSummaryDto>(Error.NotFound(
                ContractsErrorCodes.ContractNotFound,
                ContractsErrorCodes.English(ContractsErrorCodes.ContractNotFound)));
        }

        if (!await CanAccessProjectAsync(actorId, contract.ProjectId, ct).ConfigureAwait(false))
        {
            return Result.Failure<BoqImportCommitSummaryDto>(ForbiddenProject());
        }

        if (contract.Status != ContractStatus.Draft)
        {
            return Result.Failure<BoqImportCommitSummaryDto>(Error.Conflict(
                ContractsErrorCodes.BoqLocked,
                ContractsErrorCodes.English(ContractsErrorCodes.BoqLocked)));
        }

        var batch = await importService.GetAsync(batchId, ct).ConfigureAwait(false);
        if (!BatchBelongsToContract(batch, contractId, contract.ProjectId))
        {
            return Result.Failure<BoqImportCommitSummaryDto>(BatchNotFound());
        }

        var commitResult = await importService
            .CommitAsync(batchId, actorId, ct)
            .ConfigureAwait(false);

        if (commitResult.IsFailure)
        {
            return Result.Failure<BoqImportCommitSummaryDto>(commitResult.Error);
        }

        var now = DateTimeOffset.UtcNow;
        if (request?.Mappings is { Count: > 0 })
        {
            var ids = request.Mappings.Select(m => m.BoqItemId).Distinct().ToList();
            var items = await db.BoqItems
                .Where(b => b.ContractId == contractId && ids.Contains(b.Id))
                .ToDictionaryAsync(b => b.Id, ct)
                .ConfigureAwait(false);

            foreach (var mapping in request.Mappings)
            {
                if (!items.TryGetValue(mapping.BoqItemId, out var boqItem))
                {
                    continue;
                }

                var wpValid = await workPackageDirectory
                    .ExistsInProjectAsync(contract.ProjectId, mapping.WorkPackageId, ct)
                    .ConfigureAwait(false);

                if (!wpValid)
                {
                    return Result.Failure<BoqImportCommitSummaryDto>(Error.Validation(
                        ContractsErrorCodes.WpOtherProject,
                        ContractsErrorCodes.English(ContractsErrorCodes.WpOtherProject)));
                }

                boqItem.AssignWorkPackage(mapping.WorkPackageId, actorId, now);
            }
        }

        contract.SetImportBatch(batchId, actorId, now);
        await db.SaveChangesAsync(ct).ConfigureAwait(false);

        decimal? totalAmount = null;
        if (includeAmounts)
        {
            totalAmount = await db.BoqItems
                .AsNoTracking()
                .Where(b => b.ContractId == contractId && b.Kind != BoqItemKind.Group)
                .SumAsync(b => b.OriginalAmount, ct)
                .ConfigureAwait(false);
        }

        return Result.Success(new BoqImportCommitSummaryDto(
            commitResult.Value.Id,
            commitResult.Value.Status,
            commitResult.Value.RowsCommitted,
            totalAmount,
            commitResult.Value.ErrorReportFileId));
    }

    private static bool BatchBelongsToContract(ImportBatchDto? batch, Guid expectedContractId, Guid expectedProjectId)
    {
        if (batch is null)
        {
            return false;
        }

        if (!string.Equals(batch.ImportType, BoqImportHandler.TypeCode, StringComparison.Ordinal))
        {
            return false;
        }

        if (!batch.ProjectId.HasValue || batch.ProjectId.Value != expectedProjectId)
        {
            return false;
        }

        if (string.IsNullOrWhiteSpace(batch.OptionsJson))
        {
            return false;
        }

        try
        {
            using var doc = JsonDocument.Parse(batch.OptionsJson);
            if (doc.RootElement.ValueKind != JsonValueKind.Object)
            {
                return false;
            }

            if (!doc.RootElement.TryGetProperty(BoqImportHandler.ContractIdOption, out var contractProp)
                || contractProp.ValueKind != JsonValueKind.String)
            {
                return false;
            }

            return Guid.TryParse(contractProp.GetString(), out var batchContractId)
                && batchContractId != Guid.Empty
                && batchContractId == expectedContractId;
        }
        catch (JsonException)
        {
            return false;
        }
    }

    private static ImportPreviewDto RedactPreviewMonetaryFields(ImportPreviewDto preview)
    {
        var extraRawKeys = ExtractMappedMonetaryHeaders(preview.Batch.MappingJson);
        var redactedRows = preview.Rows
            .Select(row => new ImportRowDto(
                row.RowNo,
                row.Status,
                RedactJsonObject(row.RawJson, extraRawKeys),
                RedactJsonObject(row.ParsedJson, extraRawKeys),
                row.EntityId))
            .ToList();

        return preview with { Rows = redactedRows };
    }

    private static HashSet<string>? ExtractMappedMonetaryHeaders(string? mappingJson)
    {
        if (string.IsNullOrWhiteSpace(mappingJson))
        {
            return null;
        }

        try
        {
            using var doc = JsonDocument.Parse(mappingJson);
            if (doc.RootElement.ValueKind != JsonValueKind.Object)
            {
                return null;
            }

            HashSet<string>? headers = null;
            foreach (var prop in doc.RootElement.EnumerateObject())
            {
                var target = prop.Value.ValueKind == JsonValueKind.String ? prop.Value.GetString() : null;
                if (MonetaryKeys.Contains(prop.Name) && !string.IsNullOrWhiteSpace(target))
                {
                    headers ??= new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                    headers.Add(target);
                }
                else if (!string.IsNullOrWhiteSpace(target) && MonetaryKeys.Contains(target))
                {
                    headers ??= new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                    headers.Add(prop.Name);
                }
            }

            return headers;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static string? RedactJsonObject(string? json, HashSet<string>? extraKeys)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return json;
        }

        try
        {
            var node = JsonNode.Parse(json);
            if (node is not JsonObject obj)
            {
                // Fail closed if non-object payload could contain unkeyed monetary cells.
                return null;
            }

            var toRemove = new List<string>();
            foreach (var kvp in obj)
            {
                if (MonetaryKeys.Contains(kvp.Key) || (extraKeys is not null && extraKeys.Contains(kvp.Key)))
                {
                    toRemove.Add(kvp.Key);
                }
            }

            foreach (var key in toRemove)
            {
                obj.Remove(key);
            }

            return obj.ToJsonString();
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private async Task<bool> CanAccessProjectAsync(Guid actorId, Guid projectId, CancellationToken ct)
    {
        if (!tenantContext.HasTenant)
        {
            return false;
        }

        return await projectVisibility
            .CanAccessProjectAsync(tenantContext.Current.Value, actorId, projectId, ct)
            .ConfigureAwait(false);
    }

    private static Error BatchNotFound() =>
        Error.NotFound("contracts.import_batch_not_found", "Import batch was not found.");

    private static Error ForbiddenProject() =>
        Error.Forbidden(ContractsErrorCodes.ProjectAccessDenied, ContractsErrorCodes.English(ContractsErrorCodes.ProjectAccessDenied));
}
