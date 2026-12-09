namespace Construction.Docs.Core.Domain.Documents;

public static class DocumentStatus
{
    public const string Uploaded = "uploaded";
    public const string Approved = "approved";
    public const string ApprovedWithComments = "approved_with_comments";
    public const string Rejected = "rejected";
    public const string Superseded = "superseded";
    public const string Void = "void";

    public static readonly string[] All = [Uploaded, Approved, ApprovedWithComments, Rejected, Superseded, Void];
}
