using Construction.Docs.Contracts;
using Construction.Docs.Contracts.Dtos;
using Construction.Docs.Contracts.Events;
using Construction.Docs.Core.Application;
using Construction.Docs.Core.Domain.Documents;
using Construction.Docs.Infrastructure.Persistence;
using Construction.Kernel;
using Construction.Kernel.Tenancy;
using Construction.Platform.Contracts;
using Construction.Platform.Contracts.Identity;
using Construction.Platform.Core.Application.Files;
using Construction.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.Logging;

namespace Construction.Docs.Infrastructure.Application;

internal sealed class DocumentService(
    DocsDbContext db,
    ITenantContext tenantContext,
    IProjectContext projects,
    IFileEvidenceGateway fileEvidence,
    IFileService fileService,
    ILogger<DocumentService> logger) : IDocumentService
{
    private const int MaximumLinks = 50;

    public async Task<Result<DocumentDetail>> RegisterAsync(
        Guid actorId,
        RegisterDocumentRequest request,
        CancellationToken cancellationToken = default)
    {
        if (actorId == Guid.Empty || request is null || request.ProjectId == Guid.Empty || request.FileId == Guid.Empty)
        {
            return Failure<DocumentDetail>(InputInvalid());
        }
        if (!tenantContext.HasTenant) return Failure<DocumentDetail>(TenantRequired());

        var access = await projects.EnsureAccessAsync(
            request.ProjectId, true, DocsPermissions.Create, cancellationToken).ConfigureAwait(false);
        if (access.IsFailure) return Failure<DocumentDetail>(access.Error);
        if (request.Links is { Count: > MaximumLinks })
        {
            return Failure<DocumentDetail>(Error.Validation(DocsErrorCodes.DocumentInputInvalid,
                "A document can have at most 50 record links."));
        }

        var documentId = Guid.CreateVersion7();
        var revisionId = Guid.CreateVersion7();
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var file = await GetUsableFileAsync(transaction, request.FileId, cancellationToken).ConfigureAwait(false);
            if (file.IsFailure)
            {
                await transaction.RollbackAsync(cancellationToken).ConfigureAwait(false);
                return Failure<DocumentDetail>(file.Error);
            }
            if (!string.IsNullOrWhiteSpace(request.ExternalRef) &&
                await db.Documents.AnyAsync(x => x.ProjectId == request.ProjectId && x.ExternalRef == request.ExternalRef.Trim(), cancellationToken)
                    .ConfigureAwait(false))
            {
                await transaction.RollbackAsync(cancellationToken).ConfigureAwait(false);
                return Failure<DocumentDetail>(DuplicateExternalRef());
            }

            var document = Document.Register(
                documentId, tenantContext.Current, request.ProjectId, request.DocumentTypeCode,
                request.TitleAr, request.TitleEn, request.DisciplineCode, request.WorkPackageId, request.PartyId,
                request.ExternalRef, revisionId, request.RevisionLabel, request.FileId, file.Value.Sha256,
                request.IssueDate, request.ReceivedDate ?? DateOnly.FromDateTime(DateTime.UtcNow));
            foreach (var link in request.Links ?? [])
            {
                if (link is null || link.TargetId == Guid.Empty)
                    throw new ArgumentException("Each record link needs a valid target id.");
                document.AddLink(Guid.CreateVersion7(), link.LinkType, link.TargetModule, link.TargetId);
            }

            db.Documents.Add(document);
            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);

            var warnings = await LinkFileAsync(request.FileId, revisionId, actorId, request.Links, document.TitleAr,
                cancellationToken).ConfigureAwait(false);
            return Result.Success(ToDetail(document, warnings));
        }
        catch (DomainRuleViolation exception)
        {
            await transaction.RollbackAsync(cancellationToken).ConfigureAwait(false);
            return Failure<DocumentDetail>(Error.Validation(exception.Code, DocsErrorCodes.English(exception.Code)));
        }
        catch (ArgumentException exception)
        {
            await transaction.RollbackAsync(cancellationToken).ConfigureAwait(false);
            return Failure<DocumentDetail>(Error.Validation(DocsErrorCodes.DocumentInputInvalid, exception.Message));
        }
        catch (DbUpdateException exception) when (IsUniqueViolation(exception, "ux_documents_external_ref"))
        {
            await transaction.RollbackAsync(cancellationToken).ConfigureAwait(false);
            return Failure<DocumentDetail>(DuplicateExternalRef());
        }
    }

    public async Task<Result<IReadOnlyList<DocumentListItem>>> ListAsync(
        Guid? projectId,
        string? status,
        CancellationToken cancellationToken = default)
    {
        if (!tenantContext.HasTenant) return Failure<IReadOnlyList<DocumentListItem>>(TenantRequired());
        var query = db.Documents.AsNoTracking().Include(x => x.Revisions).AsQueryable();
        if (projectId.HasValue)
        {
            if (projectId.Value == Guid.Empty) return Failure<IReadOnlyList<DocumentListItem>>(InputInvalid());
            var access = await projects.EnsureAccessAsync(
                projectId.Value, false, DocsPermissions.View, cancellationToken).ConfigureAwait(false);
            if (access.IsFailure) return Failure<IReadOnlyList<DocumentListItem>>(access.Error);
            query = query.Where(x => x.ProjectId == projectId.Value);
        }
        else
        {
            var visible = await projects.GetVisibleProjectsAsync(cancellationToken).ConfigureAwait(false);
            IEnumerable<Guid> candidateProjectIds = visible.HasViewAll
                ? await db.Documents.AsNoTracking().Select(x => x.ProjectId).Distinct()
                    .ToListAsync(cancellationToken).ConfigureAwait(false)
                : visible.ProjectIds;
            var allowedProjects = new List<Guid>();
            foreach (var visibleProjectId in candidateProjectIds)
            {
                var access = await projects.EnsureAccessAsync(
                    visibleProjectId, false, DocsPermissions.View, cancellationToken).ConfigureAwait(false);
                if (access.IsSuccess) allowedProjects.Add(visibleProjectId);
            }
            if (allowedProjects.Count == 0) return Result.Success<IReadOnlyList<DocumentListItem>>([]);
            query = query.Where(x => allowedProjects.Contains(x.ProjectId));
        }

        if (!string.IsNullOrWhiteSpace(status))
        {
            var normalized = status.Trim().ToLowerInvariant();
            if (!DocumentStatus.All.Contains(normalized, StringComparer.Ordinal))
                return Failure<IReadOnlyList<DocumentListItem>>(Error.Validation(
                    DocsErrorCodes.DocumentInputInvalid, "The requested document status is invalid."));
            query = query.Where(x => x.Status == normalized);
        }

        var rows = await query.OrderByDescending(x => x.UpdatedAt).Take(500)
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        return Result.Success<IReadOnlyList<DocumentListItem>>(rows.Select(ToListItem).ToArray());
    }

    public async Task<Result<DocumentDetail>> GetAsync(Guid documentId, CancellationToken cancellationToken = default)
    {
        if (documentId == Guid.Empty) return Failure<DocumentDetail>(InputInvalid());
        if (!tenantContext.HasTenant) return Failure<DocumentDetail>(TenantRequired());
        var document = await LoadDocumentAsync(documentId, cancellationToken).ConfigureAwait(false);
        if (document is null) return Failure<DocumentDetail>(NotFound());
        var access = await projects.EnsureAccessAsync(
            document.ProjectId, false, DocsPermissions.View, cancellationToken).ConfigureAwait(false);
        return access.IsFailure ? Failure<DocumentDetail>(access.Error) : Result.Success(ToDetail(document));
    }

    public async Task<Result<DocumentRevisionDto>> AddRevisionAsync(
        Guid actorId,
        Guid documentId,
        AddDocumentRevisionRequest request,
        CancellationToken cancellationToken = default)
    {
        if (actorId == Guid.Empty || documentId == Guid.Empty || request is null || request.FileId == Guid.Empty)
            return Failure<DocumentRevisionDto>(InputInvalid());
        if (!tenantContext.HasTenant) return Failure<DocumentRevisionDto>(TenantRequired());
        var document = await LoadDocumentAsync(documentId, cancellationToken).ConfigureAwait(false);
        if (document is null) return Failure<DocumentRevisionDto>(NotFound());
        var access = await projects.EnsureAccessAsync(
            document.ProjectId, true, DocsPermissions.Update, cancellationToken).ConfigureAwait(false);
        if (access.IsFailure) return Failure<DocumentRevisionDto>(access.Error);

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var file = await GetUsableFileAsync(transaction, request.FileId, cancellationToken).ConfigureAwait(false);
            if (file.IsFailure)
            {
                await transaction.RollbackAsync(cancellationToken).ConfigureAwait(false);
                return Failure<DocumentRevisionDto>(file.Error);
            }
            var revision = document.AddRevision(Guid.CreateVersion7(), request.FileId, request.RevisionLabel,
                file.Value.Sha256, request.IssueDate, DateOnly.FromDateTime(DateTime.UtcNow), request.ChangeNote);
            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
            var warnings = await LinkFileAsync(request.FileId, revision.Id, actorId, null, document.TitleAr,
                cancellationToken).ConfigureAwait(false);
            return Result.Success(ToRevision(revision, warnings));
        }
        catch (DomainRuleViolation exception)
        {
            await transaction.RollbackAsync(cancellationToken).ConfigureAwait(false);
            return Failure<DocumentRevisionDto>(Error.Validation(exception.Code, DocsErrorCodes.English(exception.Code)));
        }
        catch (ArgumentException exception)
        {
            await transaction.RollbackAsync(cancellationToken).ConfigureAwait(false);
            return Failure<DocumentRevisionDto>(Error.Validation(DocsErrorCodes.DocumentInputInvalid, exception.Message));
        }
        catch (DbUpdateConcurrencyException)
        {
            await transaction.RollbackAsync(cancellationToken).ConfigureAwait(false);
            return Failure<DocumentRevisionDto>(ConcurrencyConflict());
        }
        catch (DbUpdateException exception) when (IsUniqueViolation(exception, "ux_document_revisions_file"))
        {
            await transaction.RollbackAsync(cancellationToken).ConfigureAwait(false);
            return Failure<DocumentRevisionDto>(Error.Conflict(DocsErrorCodes.SameFileAsCurrentRevision,
                DocsErrorCodes.English(DocsErrorCodes.SameFileAsCurrentRevision)));
        }
        catch (DbUpdateException exception) when (IsUniqueViolation(exception, "ux_document_revisions_label"))
        {
            await transaction.RollbackAsync(cancellationToken).ConfigureAwait(false);
            return Failure<DocumentRevisionDto>(Error.Conflict(DocsErrorCodes.RevisionLabelExists,
                DocsErrorCodes.English(DocsErrorCodes.RevisionLabelExists)));
        }
    }

    public async Task<Result<DocumentDetail>> RecordDecisionAsync(
        Guid actorId,
        Guid documentId,
        Guid revisionId,
        RecordDocumentDecisionRequest request,
        CancellationToken cancellationToken = default)
    {
        if (actorId == Guid.Empty || documentId == Guid.Empty || revisionId == Guid.Empty || request is null)
            return Failure<DocumentDetail>(InputInvalid());
        if (!tenantContext.HasTenant) return Failure<DocumentDetail>(TenantRequired());
        var document = await LoadDocumentAsync(documentId, cancellationToken).ConfigureAwait(false);
        if (document is null) return Failure<DocumentDetail>(NotFound());
        var access = await projects.EnsureAccessAsync(
            document.ProjectId, true, DocsPermissions.RecordDecision, cancellationToken).ConfigureAwait(false);
        if (access.IsFailure) return Failure<DocumentDetail>(access.Error);

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var decisionCode = request.DecisionCode?.Trim().ToUpperInvariant() ?? "";
            document.RecordDecision(revisionId, decisionCode, request.Note, actorId, DateTime.UtcNow);
            var revision = document.Revisions.Single(x => x.Id == revisionId);
            if (decisionCode is "A" or "B")
            {
                var outbox = new EfOutboxWriter(db, tenantContext);
                outbox.Publish(new DocumentRevisionApprovedV1(
                    document.Id,
                    document.ProjectId,
                    revision.Id,
                    revision.RevisionNo,
                    revision.RevisionLabel,
                    revision.FileId,
                    document.DocumentTypeCode,
                    decisionCode,
                    revision.Status,
                    actorId,
                    revision.DecidedAt ?? DateTime.UtcNow), document.ProjectId, actorId);
            }
            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
            return Result.Success(ToDetail(document));
        }
        catch (DomainRuleViolation exception)
        {
            await transaction.RollbackAsync(cancellationToken).ConfigureAwait(false);
            var error = exception.Code == DocsErrorCodes.RevisionDecisionFinal
                ? Error.Conflict(exception.Code, DocsErrorCodes.English(exception.Code))
                : Error.Validation(exception.Code, DocsErrorCodes.English(exception.Code));
            return Failure<DocumentDetail>(error);
        }
        catch (DbUpdateConcurrencyException)
        {
            await transaction.RollbackAsync(cancellationToken).ConfigureAwait(false);
            return Failure<DocumentDetail>(ConcurrencyConflict());
        }
    }

    public async Task<Result<DocumentDetail>> VoidAsync(
        Guid actorId,
        Guid documentId,
        CancellationToken cancellationToken = default)
    {
        if (actorId == Guid.Empty || documentId == Guid.Empty) return Failure<DocumentDetail>(InputInvalid());
        if (!tenantContext.HasTenant) return Failure<DocumentDetail>(TenantRequired());
        var document = await LoadDocumentAsync(documentId, cancellationToken).ConfigureAwait(false);
        if (document is null) return Failure<DocumentDetail>(NotFound());
        var access = await projects.EnsureAccessAsync(
            document.ProjectId, true, DocsPermissions.Update, cancellationToken).ConfigureAwait(false);
        if (access.IsFailure) return Failure<DocumentDetail>(access.Error);

        try
        {
            document.Void();
            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            return Result.Success(ToDetail(document));
        }
        catch (DomainRuleViolation exception)
        {
            return Failure<DocumentDetail>(Error.Conflict(exception.Code, DocsErrorCodes.English(exception.Code)));
        }
        catch (DbUpdateConcurrencyException)
        {
            return Failure<DocumentDetail>(ConcurrencyConflict());
        }
    }

    private async Task<Document?> LoadDocumentAsync(Guid id, CancellationToken cancellationToken) =>
        await db.Documents.Include(x => x.Revisions).Include(x => x.Links)
            .SingleOrDefaultAsync(x => x.Id == id, cancellationToken).ConfigureAwait(false);

    private async Task<Result<FileMetadataDto>> GetUsableFileAsync(
        IDbContextTransaction transaction,
        Guid fileId,
        CancellationToken cancellationToken)
    {
        var state = await fileEvidence.GetStateAsync(db.Database.GetDbConnection(),
            transaction.GetDbTransaction(), fileId, cancellationToken).ConfigureAwait(false);
        if (state is null)
            return Result.Failure<FileMetadataDto>(Error.NotFound(
                DocsErrorCodes.FileNotFound, DocsErrorCodes.English(DocsErrorCodes.FileNotFound)));
        if (!state.IsUsableAsEvidence)
        {
            return Result.Failure<FileMetadataDto>(Error.Conflict(
                DocsErrorCodes.FileInfected, DocsErrorCodes.English(DocsErrorCodes.FileInfected)));
        }

        var metadata = await fileService.GetAsync(fileId, cancellationToken).ConfigureAwait(false);
        return metadata is { IsDownloadable: true, ScanStatus: "clean" }
            ? Result.Success(metadata)
            : Result.Failure<FileMetadataDto>(Error.NotFound(
                DocsErrorCodes.FileNotFound, DocsErrorCodes.English(DocsErrorCodes.FileNotFound)));
    }

    private async Task<IReadOnlyList<string>> LinkFileAsync(
        Guid fileId,
        Guid revisionId,
        Guid actorId,
        IReadOnlyList<DocumentLinkInput>? links,
        string title,
        CancellationToken cancellationToken)
    {
        var failed = false;
        try
        {
            var targets = new List<CreateFileLinkRequest>
            {
                new("docs.document_revision", revisionId, "document", title)
            };
            targets.AddRange((links ?? []).Select(link => new CreateFileLinkRequest(
                $"{link.TargetModule.Trim().ToLowerInvariant()}.{link.LinkType.Trim().ToLowerInvariant()}",
                link.TargetId, "document", title)));
            foreach (var target in targets)
            {
                var result = await fileService.AddLinkAsync(fileId, target, actorId, cancellationToken).ConfigureAwait(false);
                if (result.IsSuccess) continue;
                failed = true;
                logger.LogWarning("Could not link Docs file {FileId} to {EntityType} {EntityId}: {ErrorCode}",
                    fileId, target.EntityType, target.EntityId, result.Error.Code);
            }
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            logger.LogWarning(exception, "Could not link Docs file {FileId} to revision {RevisionId}", fileId, revisionId);
            failed = true;
        }
        return failed ? [DocsErrorCodes.FileLinkFailed] : [];
    }

    private static DocumentListItem ToListItem(Document document)
    {
        var current = document.Revisions.SingleOrDefault(x => x.Id == document.CurrentRevisionId);
        return new DocumentListItem(document.Id, document.ProjectId, document.DocumentTypeCode,
            document.TitleAr, document.TitleEn, document.DisciplineCode, document.WorkPackageId, document.PartyId,
            document.ExternalRef, document.Status, current?.RevisionNo, current?.RevisionLabel, document.UpdatedAt);
    }

    private static DocumentDetail ToDetail(Document document, IReadOnlyList<string>? warnings = null) =>
        new(document.Id, document.ProjectId, document.DocumentTypeCode, document.TitleAr, document.TitleEn,
            document.DisciplineCode, document.WorkPackageId, document.PartyId, document.ExternalRef,
            document.Status, document.CurrentRevisionId,
            document.Revisions.OrderBy(x => x.RevisionNo).Select(x => ToRevision(x)).ToArray(),
            document.Links.OrderBy(x => x.CreatedAt).Select(x => new DocumentLinkDto(
                x.Id, x.LinkType, x.TargetModule, x.TargetId)).ToArray(), warnings ?? []);

    private static DocumentRevisionDto ToRevision(DocumentRevision revision, IReadOnlyList<string>? warnings = null) =>
        new(revision.Id, revision.RevisionNo, revision.RevisionLabel, revision.FileId, revision.ContentSha256, revision.Status,
            revision.IsCurrent, revision.IssueDate, revision.ReceivedDate, revision.ChangeNote,
            revision.DecisionCode, revision.DecisionNote, revision.DecidedAt, revision.DecidedBy, warnings ?? []);

    private static bool IsUniqueViolation(DbUpdateException exception, string constraintName) =>
        exception.InnerException is Npgsql.PostgresException
        {
            SqlState: Npgsql.PostgresErrorCodes.UniqueViolation
        } postgres && postgres.ConstraintName == constraintName;

    private static Error InputInvalid() => Error.Validation(
        DocsErrorCodes.DocumentInputInvalid, DocsErrorCodes.English(DocsErrorCodes.DocumentInputInvalid));

    private static Error DuplicateExternalRef() => Error.Conflict(
        DocsErrorCodes.DuplicateExternalRef, DocsErrorCodes.English(DocsErrorCodes.DuplicateExternalRef));

    private static Error TenantRequired() => Error.Forbidden(
        "platform.tenant_context_required", "An active tenant is required.");

    private static Error NotFound() => Error.NotFound(
        DocsErrorCodes.DocumentNotFound, DocsErrorCodes.English(DocsErrorCodes.DocumentNotFound));

    private static Error ConcurrencyConflict() => Error.Conflict(
        DocsErrorCodes.DocumentConcurrencyConflict, DocsErrorCodes.English(DocsErrorCodes.DocumentConcurrencyConflict));

    private static Result<T> Failure<T>(Error error) => Result.Failure<T>(error);
}
