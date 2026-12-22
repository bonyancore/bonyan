using Construction.Docs.Contracts;
using Construction.Docs.Core.Domain.Documents;
using Construction.Kernel;
using Construction.Kernel.Tenancy;
using Xunit;

namespace Construction.Docs.Domain.Tests;

public sealed class DocumentRevisionTests
{
    private static readonly TenantId Tenant = new(Guid.Parse("11111111-1111-1111-1111-111111111111"));
    private static readonly DateOnly Today = new(2026, 12, 8);

    [Fact]
    public void Registration_creates_first_current_revision_and_keeps_metadata()
    {
        var documentId = Guid.NewGuid();
        var revisionId = Guid.NewGuid();
        var document = Register(documentId, revisionId, Guid.NewGuid());

        Assert.Equal(documentId, document.Id);
        Assert.Equal("drawing", document.DocumentTypeCode);
        Assert.Equal("لوحة الدور الأول", document.TitleAr);
        Assert.Equal("مخطط", document.DisciplineCode);
        Assert.Equal(revisionId, document.CurrentRevisionId);
        Assert.Single(document.Revisions);
        Assert.True(document.Revisions.Single().IsCurrent);
        Assert.Equal("uploaded", document.Status);
    }

    [Fact]
    public void Approving_new_revision_supersedes_previous_approved_revision()
    {
        var firstFileId = Guid.NewGuid();
        var firstRevision = Guid.NewGuid();
        var document = Register(Guid.NewGuid(), firstRevision, firstFileId);
        var actor = Guid.NewGuid();
        document.RecordDecision(firstRevision, "A", null, actor, DateTime.UtcNow);

        var second = document.AddRevision(Guid.NewGuid(), Guid.NewGuid(), "B", null, Today, Today, "تعديل الأبعاد");
        Assert.Equal(firstRevision, document.CurrentRevisionId);
        Assert.True(document.Revisions.Single(x => x.Id == firstRevision).IsCurrent);
        Assert.False(second.IsCurrent);

        document.RecordDecision(second.Id, "B", "تمت الموافقة مع ملاحظات", actor, DateTime.UtcNow);

        var previous = document.Revisions.Single(x => x.Id == firstRevision);
        Assert.Equal(DocumentStatus.Superseded, previous.Status);
        Assert.False(previous.IsCurrent);
        Assert.Equal(firstRevision, second.SupersedesRevisionId);
        Assert.Equal(DocumentStatus.ApprovedWithComments, second.Status);
        Assert.True(second.IsCurrent);
        Assert.Equal(second.Id, document.CurrentRevisionId);
        Assert.Equal(DocumentStatus.ApprovedWithComments, document.Status);
    }

    [Fact]
    public void Adding_revision_requires_a_different_file_and_change_note()
    {
        var fileId = Guid.NewGuid();
        var document = Register(Guid.NewGuid(), Guid.NewGuid(), fileId);

        var sameFile = Assert.Throws<DomainRuleViolation>(() =>
            document.AddRevision(Guid.NewGuid(), fileId, "B", null, Today, Today, "التغيير"));
        Assert.Equal(DocsErrorCodes.SameFileAsCurrentRevision, sameFile.Code);

        var noChangeNote = Assert.Throws<DomainRuleViolation>(() =>
            document.AddRevision(Guid.NewGuid(), Guid.NewGuid(), "B", null, Today, Today, " "));
        Assert.Equal(DocsErrorCodes.ChangeNoteRequired, noChangeNote.Code);
    }

    [Fact]
    public void Rejection_requires_note_and_keeps_approved_current_revision()
    {
        var document = Register(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        var current = document.Revisions.Single();
        document.RecordDecision(current.Id, "A", null, Guid.NewGuid(), DateTime.UtcNow);
        var proposal = document.AddRevision(Guid.NewGuid(), Guid.NewGuid(), "B", null, Today, Today, "تعديل");

        var missingNote = Assert.Throws<DomainRuleViolation>(() =>
            document.RecordDecision(proposal.Id, "C", null, Guid.NewGuid(), DateTime.UtcNow));
        Assert.Equal(DocsErrorCodes.DecisionNoteRequired, missingNote.Code);

        document.RecordDecision(proposal.Id, "C", "راجع التفاصيل", Guid.NewGuid(), DateTime.UtcNow);
        Assert.Equal(DocumentStatus.Rejected, proposal.Status);
        Assert.Equal(current.Id, document.CurrentRevisionId);
        Assert.Equal(DocumentStatus.Approved, document.Status);
        Assert.True(current.IsCurrent);
    }

    [Fact]
    public void Void_document_marks_it_void_and_blocks_further_changes()
    {
        var document = Register(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());

        document.Void();

        Assert.Equal(DocumentStatus.Void, document.Status);
        var addRevision = Assert.Throws<DomainRuleViolation>(() =>
            document.AddRevision(Guid.NewGuid(), Guid.NewGuid(), "B", null, Today, Today, "تعديل"));
        Assert.Equal(DocsErrorCodes.DocumentVoid, addRevision.Code);
        var voidAgain = Assert.Throws<DomainRuleViolation>(() => document.Void());
        Assert.Equal(DocsErrorCodes.DocumentVoid, voidAgain.Code);
    }

    private static Document Register(Guid documentId, Guid revisionId, Guid fileId) => Document.Register(
        documentId, Tenant, Guid.NewGuid(), " Drawing ", "لوحة الدور الأول", "First floor drawing",
        " مخطط ", Guid.NewGuid(), Guid.NewGuid(), "D-001", revisionId, "A", fileId,
        null, Today, Today);
}
