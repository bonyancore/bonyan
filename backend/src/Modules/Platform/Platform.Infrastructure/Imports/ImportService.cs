using System.Data.Common;
using System.Security.Cryptography;
using System.Text.Json;
using Construction.Kernel;
using Construction.Kernel.Tenancy;
using Construction.Platform.Contracts;
using Construction.Platform.Core.Application.Audit;
using Construction.Platform.Core.Application.Files;
using Construction.Platform.Core.Application.Imports;
using Construction.Platform.Core.Application.NumberSeries;
using Construction.Platform.Core.Domain.Imports;
using Construction.Platform.Infrastructure.Imports.Parsing;
using Construction.Platform.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace Construction.Platform.Infrastructure.Imports;

/// <summary>
/// The PLT-210 pipeline. Creation stores the source through the real file service and allocates the
/// <c>IMP</c> number inside the same transaction; parsing runs in the parse job; commit is resumable and
/// writes at most 1,000 rows per transaction. Platform never writes another module's tables: the handler
/// does, inside the transaction this service opens.
/// </summary>
public sealed class ImportService(
    PlatformDbContext db,
    IEnumerable<IImportTypeHandler> handlers,
    IFileService files,
    INumberAllocator numbers,
    IImportFileReader reader,
    IAuditLog audit,
    ITenantContext tenantContext,
    IClock clock,
    IEnumerable<IImportErrorMessageProvider>? errorMessageProviders = null) : IImportService
{
    private const int ChunkSize = 1_000;
    private const int PreviewRows = 200;
    private const int MaxActiveBatchesPerTenant = 2;

    private IReadOnlyList<IImportTypeHandler> Handlers => handlers.ToList();

    public async Task<IReadOnlyList<ImportTypeDto>> ListTypesAsync(
        Func<string, Task<bool>> canRun,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(canRun);

        var result = new List<ImportTypeDto>();

        foreach (var handler in Handlers)
        {
            if (!await canRun(handler.PermissionCode).ConfigureAwait(false))
            {
                continue;
            }

            result.Add(ToDto(handler));
        }

        return await Task.FromResult(result).ConfigureAwait(false);
    }

    public async Task<Result<ImportBatchDto>> CreateAsync(
        CreateImportRequest request,
        Stream file,
        string? fileName,
        string? contentType,
        Guid actorId,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(file);

        var handler = FindHandler(request.TypeCode);
        if (handler is null)
        {
            return Fail<ImportBatchDto>(
                PlatformErrorCodes.ImportTypeUnknown, "Unknown import type.", ErrorType.NotFound);
        }

        var mode = string.Equals(request.Mode, "skip_errors", StringComparison.OrdinalIgnoreCase)
            ? ImportMode.SkipErrors
            : ImportMode.AllOrNothing;

        if (mode == ImportMode.SkipErrors && !handler.SupportsSkipErrors)
        {
            return Fail<ImportBatchDto>(
                "platform.import_skip_errors_unsupported",
                "This import type does not support skipping errors.",
                ErrorType.Validation);
        }

        var active = await db.ImportBatches.CountAsync(
            batch => batch.Status == ImportBatchStatus.Uploaded
                || batch.Status == ImportBatchStatus.Parsing
                || batch.Status == ImportBatchStatus.PreviewReady
                || batch.Status == ImportBatchStatus.Committing,
            cancellationToken).ConfigureAwait(false);

        if (active >= MaxActiveBatchesPerTenant)
        {
            return Fail<ImportBatchDto>(
                PlatformErrorCodes.ImportBatchLimit,
                "Too many open import batches.",
                ErrorType.Conflict);
        }

        using var buffer = new MemoryStream();
        await file.CopyToAsync(buffer, cancellationToken).ConfigureAwait(false);
        var bytes = buffer.ToArray();

        if (bytes.Length == 0)
        {
            return Fail<ImportBatchDto>(
                "platform.file_type_blocked", "The uploaded file is empty.", ErrorType.Validation);
        }

        var sha256 = Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();

        var created = await files.CreateUploadAsync(
            new CreateUploadRequest(
                string.IsNullOrWhiteSpace(contentType) ? "application/octet-stream" : contentType,
                bytes.Length,
                "general",
                fileName,
                sha256,
                ClientRef: null,
                request.ProjectId,
                EntityType: "import_batch",
                EntityId: null,
                Visibility: "internal"),
            actorId,
            cancellationToken).ConfigureAwait(false);

        if (created.IsFailure)
        {
            return Result.Failure<ImportBatchDto>(created.Error);
        }

        var stored = await files.StoreContentAsync(
            created.Value.FileId,
            new MemoryStream(bytes, writable: false),
            bytes.Length,
            sha256,
            cancellationToken).ConfigureAwait(false);

        if (stored.IsFailure)
        {
            return Result.Failure<ImportBatchDto>(stored.Error);
        }

        var now = clock.UtcNow;
        var tenant = tenantContext.Current;
        var connection = db.Database.GetDbConnection();
        await db.Database.OpenConnectionAsync(cancellationToken).ConfigureAwait(false);

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken)
            .ConfigureAwait(false);

        AllocatedNumber number;
        try
        {
            number = await numbers.AllocateAsync(
                connection,
                transaction.GetDbTransaction(),
                new NumberRequest("IMP", request.ProjectId, EntityType: "import_batch"),
                cancellationToken).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            await transaction.RollbackAsync(cancellationToken).ConfigureAwait(false);
            return Fail<ImportBatchDto>(
                "platform.number_series_unavailable", exception.Message, ErrorType.Failure);
        }

        var batch = ImportBatch.Create(
            Guid.CreateVersion7(),
            tenant,
            number.Number,
            handler.Code,
            created.Value.FileId,
            mode,
            request.ProjectId,
            request.SourceLabel,
            request.OptionsJson,
            sha256,
            actorId,
            now);

        db.ImportBatches.Add(batch);
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);

        return Result.Success(ToDto(batch));
    }

    public async Task<ImportBatchDto?> GetAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var batch = await db.ImportBatches.AsNoTracking()
            .FirstOrDefaultAsync(row => row.Id == id, cancellationToken).ConfigureAwait(false);

        return batch is null ? null : ToDto(batch);
    }

    public async Task<ImportPreviewDto?> GetPreviewAsync(
        Guid id,
        int take = PreviewRows,
        CancellationToken cancellationToken = default)
    {
        var batch = await db.ImportBatches.AsNoTracking()
            .FirstOrDefaultAsync(row => row.Id == id, cancellationToken).ConfigureAwait(false);

        if (batch is null)
        {
            return null;
        }

        var size = Math.Clamp(take, 1, PreviewRows);

        var rows = await db.ImportRows.AsNoTracking()
            .Where(row => row.BatchId == id)
            .OrderBy(row => row.RowNo)
            .Take(size + 1)
            .ToListAsync(cancellationToken).ConfigureAwait(false);

        var errors = await db.ImportRowErrors.AsNoTracking()
            .Where(error => error.BatchId == id)
            .OrderBy(error => error.RowNo)
            .Take(size * 4)
            .ToListAsync(cancellationToken).ConfigureAwait(false);

        return new ImportPreviewDto(
            ToDto(batch),
            rows.Take(size).Select(ToDto).ToList(),
            errors.Select(ToDto).ToList(),
            rows.Count > size);
    }

    public async Task<Result<ImportBatchDto>> RemapAsync(
        Guid id,
        IReadOnlyDictionary<string, string> mapping,
        Guid actorId,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(mapping);

        var batch = await db.ImportBatches.FirstOrDefaultAsync(row => row.Id == id, cancellationToken)
            .ConfigureAwait(false);

        if (batch is null)
        {
            return NotFound<ImportBatchDto>();
        }

        if (!ImportBatchRules.CanStartParsing(batch.Status))
        {
            return InvalidState<ImportBatchDto>();
        }

        var connection = db.Database.GetDbConnection();
        await db.Database.OpenConnectionAsync(cancellationToken).ConfigureAwait(false);
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken)
            .ConfigureAwait(false);

        batch.SetMapping(JsonSerializer.Serialize(mapping), clock.UtcNow);
        batch.MarkParsing(clock.UtcNow);

        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        await audit.WriteAsync(
            connection,
            transaction.GetDbTransaction(),
            new AuditEntry(
                tenantContext.Current.Value,
                actorId,
                "import_batch",
                batch.Id,
                "import.remapped",
                After: JsonSerializer.Serialize(mapping)),
            cancellationToken).ConfigureAwait(false);

        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);

        return Result.Success(ToDto(batch));
    }

    public async Task<Result<ImportCommitResultDto>> CommitAsync(
        Guid id,
        Guid actorId,
        CancellationToken cancellationToken = default)
    {
        var batch = await db.ImportBatches.FirstOrDefaultAsync(row => row.Id == id, cancellationToken)
            .ConfigureAwait(false);

        if (batch is null)
        {
            return NotFound<ImportCommitResultDto>();
        }

        if (!ImportBatchRules.CanCommit(batch.Status))
        {
            return InvalidState<ImportCommitResultDto>();
        }

        var handler = FindHandler(batch.ImportType);
        if (handler is null)
        {
            return Fail<ImportCommitResultDto>(
                PlatformErrorCodes.ImportTypeUnknown, "Unknown import type.", ErrorType.NotFound);
        }

        if (batch.Mode == ImportMode.SkipErrors && !handler.SupportsSkipErrors)
        {
            return Fail<ImportCommitResultDto>(
                "platform.import_skip_errors_unsupported",
                "This import type does not support skipping errors.",
                ErrorType.Validation);
        }

        if (batch.Mode == ImportMode.AllOrNothing && batch.RowsError > 0)
        {
            return Fail<ImportCommitResultDto>(
                PlatformErrorCodes.ImportHasErrors, "Errors block the import.", ErrorType.Validation);
        }

        if (handler.RequiresSecondVerification
            && (batch.VerifiedBy is null || batch.VerifiedBy == batch.CreatedBy))
        {
            return Fail<ImportCommitResultDto>(
                PlatformErrorCodes.ImportVerificationRequired,
                "A second user must verify this import before it is committed.",
                ErrorType.Conflict);
        }

        var connection = db.Database.GetDbConnection();
        await db.Database.OpenConnectionAsync(cancellationToken).ConfigureAwait(false);

        // One committer per batch: a second parallel call returns 409 instead of double-committing.
        // The session advisory lock is released when the connection closes, so a crashed commit
        // can still be resumed by a new call later.
        var lockKey = batch.Id.ToString();
        if (!await TryAdvisoryLockAsync(connection, lockKey, cancellationToken).ConfigureAwait(false))
        {
            await db.Database.CloseConnectionAsync().ConfigureAwait(false);
            return InvalidState<ImportCommitResultDto>();
        }

        try
        {
            return await CommitLockedAsync(batch, handler, actorId, connection, cancellationToken)
                .ConfigureAwait(false);
        }
        finally
        {
            await UnlockAdvisoryLockAsync(connection, lockKey).ConfigureAwait(false);
        }
    }

    private async Task<Result<ImportCommitResultDto>> CommitLockedAsync(
        ImportBatch batch,
        IImportTypeHandler handler,
        Guid actorId,
        DbConnection connection,
        CancellationToken cancellationToken)
    {
        var id = batch.Id;

        // Only a preview_ready batch may move to committing; a resuming caller finds committing.
        if (batch.Status == ImportBatchStatus.PreviewReady)
        {
            var moved = await db.ImportBatches
                .Where(row => row.Id == id && row.Status == ImportBatchStatus.PreviewReady)
                .ExecuteUpdateAsync(
                    setters => setters.SetProperty(row => row.Status, ImportBatchStatus.Committing)
                        .SetProperty(row => row.UpdatedAt, clock.UtcNow),
                    cancellationToken)
                .ConfigureAwait(false);

            if (moved == 0)
            {
                return InvalidState<ImportCommitResultDto>();
            }

            db.Entry(batch).State = EntityState.Detached;
            batch = await db.ImportBatches.FirstAsync(row => row.Id == id, cancellationToken)
                .ConfigureAwait(false);
        }

        var context = BuildContext(batch, actorId);
        var pending = await db.ImportRows
            .Where(row => row.BatchId == id
                && (row.Status == ImportRowStatus.Ok || row.Status == ImportRowStatus.Warning))
            .OrderBy(row => row.RowNo)
            .ToListAsync(cancellationToken).ConfigureAwait(false);

        var committed = batch.RowsCommitted;

        try
        {
            foreach (var chunk in pending.Chunk(ChunkSize))
            {
                await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken)
                    .ConfigureAwait(false);

                var inputs = chunk.Select(ToInput).ToList();
                var ids = await handler.CommitChunkAsync(
                    inputs,
                    context,
                    connection,
                    transaction.GetDbTransaction(),
                    cancellationToken).ConfigureAwait(false);

                if (ids.Count != inputs.Count)
                {
                    throw new InvalidOperationException(
                        "The import handler must return one record id per committed row.");
                }

                for (var index = 0; index < chunk.Length; index++)
                {
                    chunk[index].MarkCommitted(ids[index]);
                    db.ImportRows.Update(chunk[index]);
                }

                committed += chunk.Length;

                if (batch.Mode == ImportMode.SkipErrors)
                {
                    await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
                }

                await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
            }

            batch.MarkCommitted(committed, actorId, clock.UtcNow);
            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            batch.MarkFailed(clock.UtcNow);
            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

            return Fail<ImportCommitResultDto>(
                "platform.import_commit_failed", exception.Message, ErrorType.Failure);
        }

        await using (var auditTransaction = await db.Database.BeginTransactionAsync(cancellationToken)
            .ConfigureAwait(false))
        {
            await audit.WriteAsync(
                connection,
                auditTransaction.GetDbTransaction(),
                new AuditEntry(
                    tenantContext.Current.Value,
                    actorId,
                    "import_batch",
                    batch.Id,
                    "import_commit",
                    After: JsonSerializer.Serialize(new { batch.Number, RowsCommitted = committed })),
                cancellationToken).ConfigureAwait(false);

            await auditTransaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        }

        return Result.Success(new ImportCommitResultDto(
            batch.Id,
            ImportBatchRules.ToWire(batch.Status),
            committed,
            batch.ErrorReportFileId));
    }

    private static async Task<bool> TryAdvisoryLockAsync(
        DbConnection connection, string key, CancellationToken cancellationToken)
    {
        await using var command = CreateLockCommand(connection, "pg_try_advisory_lock", key);
        var result = await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false);
        return result is true;
    }

    private static async Task UnlockAdvisoryLockAsync(DbConnection connection, string key)
    {
        await using var command = CreateLockCommand(connection, "pg_advisory_unlock", key);
        await command.ExecuteScalarAsync(CancellationToken.None).ConfigureAwait(false);
    }

    private static DbCommand CreateLockCommand(DbConnection connection, string function, string key)
    {
        var command = connection.CreateCommand();
        command.CommandText = $"SELECT {function}(hashtextextended(@key, 0));";
        var parameter = command.CreateParameter();
        parameter.ParameterName = "key";
        parameter.Value = key;
        command.Parameters.Add(parameter);
        return command;
    }

    public async Task<Result<ImportBatchDto>> CancelAsync(
        Guid id,
        Guid actorId,
        CancellationToken cancellationToken = default)
    {
        var batch = await db.ImportBatches.FirstOrDefaultAsync(row => row.Id == id, cancellationToken)
            .ConfigureAwait(false);

        if (batch is null)
        {
            return NotFound<ImportBatchDto>();
        }

        if (!ImportBatchRules.CanCancel(batch.Status))
        {
            return InvalidState<ImportBatchDto>();
        }

        var now = clock.UtcNow;
        batch.Cancel(now);

        // Conditional guard: a commit that already moved the batch to committing wins the race.
        var moved = await db.ImportBatches
            .Where(row => row.Id == id
                && (row.Status == ImportBatchStatus.Uploaded || row.Status == ImportBatchStatus.PreviewReady))
            .ExecuteUpdateAsync(
                setters => setters.SetProperty(row => row.Status, ImportBatchStatus.Cancelled)
                    .SetProperty(row => row.UpdatedAt, now),
                cancellationToken)
            .ConfigureAwait(false);

        db.Entry(batch).State = EntityState.Detached;
        if (moved == 0)
        {
            return InvalidState<ImportBatchDto>();
        }

        _ = actorId;
        return Result.Success(ToDto(batch));
    }

    public async Task<Result<ImportBatchDto>> VerifyAsync(
        Guid id,
        bool verified,
        Guid actorId,
        CancellationToken cancellationToken = default)
    {
        var batch = await db.ImportBatches.FirstOrDefaultAsync(row => row.Id == id, cancellationToken)
            .ConfigureAwait(false);

        if (batch is null)
        {
            return NotFound<ImportBatchDto>();
        }

        if (batch.CreatedBy == actorId)
        {
            return Fail<ImportBatchDto>(
                PlatformErrorCodes.ImportVerificationRequired,
                "A different user must verify the import.",
                ErrorType.Conflict);
        }

        batch.Verify(
            actorId,
            verified ? ImportVerificationStatus.Verified : ImportVerificationStatus.Rejected,
            clock.UtcNow);

        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return Result.Success(ToDto(batch));
    }

    public async Task<Result<Stream>> BuildErrorFileAsync(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        var batch = await db.ImportBatches.AsNoTracking()
            .FirstOrDefaultAsync(row => row.Id == id, cancellationToken).ConfigureAwait(false);

        if (batch is null)
        {
            return Result.Failure<Stream>(Error.NotFound(
                PlatformErrorCodes.ImportNotFound,
                PlatformErrorCodes.English(PlatformErrorCodes.ImportNotFound)));
        }

        var errors = await db.ImportRowErrors.AsNoTracking()
            .Where(error => error.BatchId == id)
            .OrderBy(error => error.RowNo)
            .Select(error => new ImportRowErrorDto(
                error.RowNo,
                error.ColumnKey,
                error.Severity == ImportSeverity.Warning ? "warning" : "error",
                error.Code,
                error.MessageAr,
                error.MessageEn))
            .ToListAsync(cancellationToken).ConfigureAwait(false);

        return Result.Success<Stream>(new MemoryStream(ImportErrorFileWriter.Build(batch.Number, errors)));
    }

    public async Task<int> ParsePendingAsync(CancellationToken cancellationToken = default)
    {
        var pending = await db.ImportBatches
            .Where(batch => batch.Status == ImportBatchStatus.Uploaded)
            .OrderBy(batch => batch.CreatedAt)
            .Take(5)
            .ToListAsync(cancellationToken).ConfigureAwait(false);

        var parsed = 0;

        foreach (var batch in pending)
        {
            var handler = FindHandler(batch.ImportType);
            if (handler is null)
            {
                batch.MarkFailed(clock.UtcNow);
                await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
                continue;
            }

            batch.MarkParsing(clock.UtcNow);
            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

            try
            {
                await ParseAsync(batch, handler, cancellationToken).ConfigureAwait(false);
                parsed++;
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                batch.MarkFailed(clock.UtcNow);
                await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

                db.ImportRowErrors.Add(ImportRowError.Create(
                    Guid.CreateVersion7(),
                    batch.TenantId,
                    batch.Id,
                    0,
                    null,
                    ImportSeverity.Error,
                    exception is ImportFileRejectedException rejected
                        ? rejected.Code
                        : "platform.import_parse_failed",
                    null,
                    exception.Message,
                    exception.Message));
                await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            }
        }

        return parsed;
    }

    public async Task<int> PurgeExpiredRowsAsync(DateTimeOffset now, CancellationToken cancellationToken = default)
    {
        var threshold = now.AddDays(-90);

        var expired = await db.ImportBatches.AsNoTracking()
            .Where(batch => batch.Status == ImportBatchStatus.Committed
                && batch.CommittedAt != null
                && batch.CommittedAt < threshold)
            .Select(batch => batch.Id)
            .ToListAsync(cancellationToken).ConfigureAwait(false);

        if (expired.Count == 0)
        {
            return 0;
        }

        await db.ImportRowErrors
            .Where(error => expired.Contains(error.BatchId))
            .ExecuteDeleteAsync(cancellationToken).ConfigureAwait(false);

        var rows = await db.ImportRows
            .Where(row => expired.Contains(row.BatchId))
            .ExecuteDeleteAsync(cancellationToken).ConfigureAwait(false);

        return rows;
    }

    private async Task ParseAsync(
        ImportBatch batch,
        IImportTypeHandler handler,
        CancellationToken cancellationToken)
    {
        var content = await files.OpenContentAsync(batch.SourceFileId, cancellationToken)
            .ConfigureAwait(false);

        if (content.IsFailure)
        {
            throw new ImportFileRejectedException(content.Error.Code, content.Error.Message);
        }

        await using var stream = content.Value;

        var mapping = string.IsNullOrWhiteSpace(batch.Mapping)
            ? null
            : JsonSerializer.Deserialize<Dictionary<string, string>>(batch.Mapping);

        var result = await reader.ReadAsync(
            stream,
            null,
            batch.Number,
            handler.Columns,
            mapping,
            Math.Min(handler.MaxRows, ImportLimits.Default.DefaultMaxRows),
            cancellationToken).ConfigureAwait(false);

        if (result.UnmappedRequiredColumns.Count > 0)
        {
            throw new ImportFileRejectedException(
                PlatformErrorCodes.ImportMappingIncomplete,
                "A required column is not mapped: " + string.Join(", ", result.UnmappedRequiredColumns));
        }

        if (result.Rows.Count > handler.MaxRows)
        {
            throw new ImportFileRejectedException(
                PlatformErrorCodes.ImportTooManyRows, "Too many rows for this import type.");
        }

        var context = BuildContext(batch, batch.CreatedBy ?? Guid.Empty);
        var inputs = result.Rows.Select(ToInput).ToList();
        var validation = await handler.ValidateAsync(inputs, context, cancellationToken)
            .ConfigureAwait(false);

        var issues = result.Issues.Concat(validation.Issues).ToList();
        var issueRows = issues.Select(issue => issue.RowNo).ToHashSet();

        if (errorMessageProviders is not null)
        {
            foreach (var provider in errorMessageProviders)
            {
                foreach (var (code, textPair) in provider.Messages)
                {
                    ImportErrorCodes.Register(code, textPair.Ar, textPair.En);
                }
            }
        }

        foreach (var issue in issues)
        {
            var text = ImportErrorCodes.Text(issue.Code);
            db.ImportRowErrors.Add(ImportRowError.Create(
                Guid.CreateVersion7(),
                batch.TenantId,
                batch.Id,
                issue.RowNo,
                issue.ColumnKey,
                issue.Severity,
                issue.Code,
                issue.Params is null ? null : JsonSerializer.Serialize(issue.Params),
                text.Ar,
                text.En));
        }

        var errorRows = issues.Where(issue => issue.Severity == ImportSeverity.Error)
            .Select(issue => issue.RowNo).ToHashSet();
        var warningRows = issueRows.Except(errorRows).ToHashSet();

        foreach (var row in result.Rows)
        {
            var status = errorRows.Contains(row.RowNo)
                ? ImportRowStatus.Error
                : warningRows.Contains(row.RowNo) ? ImportRowStatus.Warning : ImportRowStatus.Ok;

            db.ImportRows.Add(ImportRow.Create(
                Guid.CreateVersion7(),
                batch.TenantId,
                batch.Id,
                row.RowNo,
                JsonSerializer.Serialize(row.Cells),
                JsonSerializer.Serialize(row.Parsed),
                status));
        }

        batch.SetMapping(JsonSerializer.Serialize(result.Mapping), clock.UtcNow);
        batch.MarkPreviewReady(
            result.Rows.Count,
            result.Rows.Count - errorRows.Count,
            errorRows.Count,
            warningRows.Count,
            clock.UtcNow);

        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }

    private static ImportContext BuildContext(ImportBatch batch, Guid actorId)
    {
        IReadOnlyDictionary<string, string>? options = null;
        if (!string.IsNullOrWhiteSpace(batch.Options))
        {
            options = JsonSerializer.Deserialize<Dictionary<string, string>>(batch.Options);
        }

        return new ImportContext(batch.TenantId, actorId, batch.ProjectId, batch.Mode, options);
    }

    private IImportTypeHandler? FindHandler(string code) =>
        Handlers.FirstOrDefault(handler => string.Equals(handler.Code, code, StringComparison.Ordinal));

    private static ImportRowInput ToInput(ImportRawRow row) =>
        new(row.RowNo, row.Cells, row.Parsed);

    private static ImportRowInput ToInput(ImportRow row)
    {
        var raw = string.IsNullOrWhiteSpace(row.Raw)
            ? new Dictionary<string, string?>()
            : JsonSerializer.Deserialize<Dictionary<string, string?>>(row.Raw) ?? [];

        var parsed = string.IsNullOrWhiteSpace(row.Parsed)
            ? new Dictionary<string, object?>()
            : JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(row.Parsed)?
                .ToDictionary(pair => pair.Key, pair => (object?)pair.Value) ?? [];

        return new ImportRowInput(row.RowNo, raw, parsed);
    }

    private static ImportBatchDto ToDto(ImportBatch batch) =>
        new(
            batch.Id,
            batch.Number,
            batch.ImportType,
            ImportBatchRules.ToWire(batch.Status),
            ImportBatchRules.ToWire(batch.Mode),
            batch.ProjectId,
            batch.SourceFileId,
            batch.SourceLabel,
            batch.SourceSha256,
            batch.RowsTotal,
            batch.RowsOk,
            batch.RowsError,
            batch.RowsWarning,
            batch.RowsCommitted,
            ImportBatchRules.ToWire(batch.VerificationStatus),
            batch.Mapping,
            batch.Options,
            batch.ErrorReportFileId,
            batch.CreatedAt,
            batch.CommittedAt);

    private static ImportRowDto ToDto(ImportRow row) =>
        new(row.RowNo, ImportBatchRules.ToWire(row.Status), row.Raw, row.Parsed, row.EntityId);

    private static ImportRowErrorDto ToDto(ImportRowError error) =>
        new(error.RowNo, error.ColumnKey, error.Severity == ImportSeverity.Warning ? "warning" : "error",
            error.Code, error.MessageAr, error.MessageEn);

    private static ImportTypeDto ToDto(IImportTypeHandler handler) =>
        new(
            handler.Code,
            handler.OwnerModule,
            handler.NameAr,
            handler.NameEn,
            handler.PermissionCode,
            handler.Columns.Select(column => new ImportColumnDto(
                column.Key,
                column.LabelAr,
                column.LabelEn,
                column.Type.ToString().ToLowerInvariant(),
                column.Required,
                column.Aliases ?? [],
                column.Example)).ToList(),
            handler.SupportsSkipErrors,
            handler.MaxRows,
            handler.RequiresSecondVerification,
            null);

    private static Result<T> NotFound<T>() =>
        Result.Failure<T>(Error.NotFound(
            PlatformErrorCodes.ImportNotFound, PlatformErrorCodes.English(PlatformErrorCodes.ImportNotFound)));

    private static Result<T> InvalidState<T>() =>
        Result.Failure<T>(Error.Conflict(
            PlatformErrorCodes.ImportInvalidState,
            PlatformErrorCodes.English(PlatformErrorCodes.ImportInvalidState)));

    private static Result<T> Fail<T>(string code, string message, ErrorType type)
    {
        var error = type switch
        {
            ErrorType.NotFound => Error.NotFound(code, message),
            ErrorType.Conflict => Error.Conflict(code, message),
            ErrorType.Validation => Error.Validation(code, message),
            _ => Error.Failure(code, message)
        };

        return Result.Failure<T>(error);
    }
}
