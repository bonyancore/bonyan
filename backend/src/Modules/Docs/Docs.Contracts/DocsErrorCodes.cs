namespace Construction.Docs.Contracts;

public static class DocsErrorCodes
{
    public const string DocumentNotFound = "docs.document_not_found";
    public const string FileNotFound = "docs.file_not_found";
    public const string FileInfected = "docs.file_infected";
    public const string DuplicateExternalRef = "docs.duplicate_external_ref";
    public const string SameFileAsCurrentRevision = "docs.same_file_as_current_revision";
    public const string RevisionLabelExists = "docs.revision_label_exists";
    public const string ChangeNoteRequired = "docs.change_note_required";
    public const string DocumentVoid = "docs.document_void";
    public const string DecisionInvalid = "docs.decision_invalid";
    public const string DecisionNoteRequired = "docs.decision_note_required";
    public const string FileLinkFailed = "docs.file_link_failed";
    public const string DocumentInputInvalid = "docs.document_input_invalid";
    public const string DocumentConcurrencyConflict = "docs.document_concurrency_conflict";
    public const string RevisionDecisionFinal = "docs.revision_decision_final";

    public static string Arabic(string code) => code switch
    {
        DocumentNotFound => "المستند غير موجود.",
        FileNotFound => "الملف غير موجود أو لا ينتمي إلى مساحة العمل الحالية.",
        FileInfected => "الملف لم يجتز الفحص الأمني.",
        DuplicateExternalRef => "رقم المستند الخارجي مستخدم بالفعل في هذا المشروع.",
        SameFileAsCurrentRevision => "لا يمكن استخدام نفس الملف لإضافة نسخة جديدة.",
        RevisionLabelExists => "اسم النسخة مستخدم بالفعل لهذا المستند.",
        ChangeNoteRequired => "اكتب ملخص التغيير عند إضافة نسخة جديدة.",
        DocumentVoid => "لا يمكن تعديل مستند ملغي.",
        DecisionInvalid => "قرار المستند غير صحيح.",
        DecisionNoteRequired => "اكتب ملاحظة القرار.",
        FileLinkFailed => "تم تسجيل المستند لكن تعذر إنشاء رابط الملف.",
        DocumentInputInvalid => "بيانات المستند غير صحيحة.",
        DocumentConcurrencyConflict => "المستند اتعدل بالتزامن. حدّث البيانات وحاول مرة أخرى.",
        RevisionDecisionFinal => "تم تسجيل قرار نهائي على النسخة دي بالفعل.",
        _ => "حدث خطأ في المستندات."
    };

    public static string English(string code) => code switch
    {
        DocumentNotFound => "The document was not found.",
        FileNotFound => "The file was not found in the active tenant.",
        FileInfected => "The file has not passed the security scan.",
        DuplicateExternalRef => "The external document reference already exists in this project.",
        SameFileAsCurrentRevision => "A new revision must use a different file.",
        RevisionLabelExists => "The revision label already exists for this document.",
        ChangeNoteRequired => "A change note is required when adding a revision.",
        DocumentVoid => "A void document cannot be changed.",
        DecisionInvalid => "The document decision is invalid.",
        DecisionNoteRequired => "A decision note is required.",
        FileLinkFailed => "The document was registered, but its file link could not be created.",
        DocumentInputInvalid => "The document input is invalid.",
        DocumentConcurrencyConflict => "The document changed concurrently. Reload it and retry.",
        RevisionDecisionFinal => "A final decision has already been recorded for this revision.",
        _ => "A document error occurred."
    };
}
