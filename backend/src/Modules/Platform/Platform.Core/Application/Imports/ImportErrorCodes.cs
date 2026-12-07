using System.Collections.Concurrent;

namespace Construction.Platform.Core.Application.Imports;

/// <summary>
/// The <c>import.*</c> message catalogue of spec 01 §12, in both languages. Codes are stable: they are
/// stored on the row error and shown in the error file, so a rename is a breaking change.
/// </summary>
public static class ImportErrorCodes
{
    public const string ValueRequired = "import.value_required";
    public const string ValueInvalid = "import.value_invalid";
    public const string UnknownColumn = "import.unknown_column";
    public const string DuplicateCode = "import.duplicate_code";
    public const string UnknownUnit = "import.unknown_unit";
    public const string DateUnparseable = "import.date_unparseable";
    public const string NumberUnparseable = "import.number_unparseable";
    public const string FormulaIgnored = "import.formula_ignored";
    public const string TooManyRows = "import.too_many_rows";
    public const string HasErrors = "import.has_errors";
    public const string InvalidState = "import.invalid_state";
    public const string SkipErrorsUnsupported = "import.skip_errors_unsupported";
    public const string FileTypeBlocked = "platform.file_type_blocked";
    public const string ImportTypeUnknown = "platform.import_type_unknown";
    public const string TooManyRowsInFile = "platform.import_too_many_rows";

    /// <summary>Handler-specific codes a module registers before its first import (for example <c>cost.budget_not_editable</c>).</summary>
    private static readonly ConcurrentDictionary<string, (string Ar, string En)> Extra =
        new(StringComparer.Ordinal);

    private static readonly Dictionary<string, (string Ar, string En)> Messages =
        new(StringComparer.Ordinal)
        {
            [ValueRequired] = ("الحقل مطلوب", "This field is required"),
            [ValueInvalid] = ("القيمة غير صالحة", "The value is not valid"),
            [UnknownColumn] = ("عمود غير معروف", "Unknown column"),
            [DuplicateCode] = ("الكود مكرر", "Duplicate code"),
            [UnknownUnit] = ("وحدة القياس غير معروفة", "Unknown unit"),
            [DateUnparseable] = ("التاريخ غير مقروء (ميلادي فقط)", "The date cannot be read (Gregorian only)"),
            [NumberUnparseable] = ("الرقم غير مقروء", "The number cannot be read"),
            [FormulaIgnored] = ("تم تجاهل الصيغة وقراءة القيمة المخزنة", "The formula was ignored and the stored value used"),
            [TooManyRows] = ("عدد الصفوف يتجاوز الحد", "Too many rows"),
            [HasErrors] = ("يوجد أخطاء تمنع الاستيراد", "Errors block the import"),
            [InvalidState] = ("حالة الدفعة لا تسمح بهذا الإجراء", "The batch state does not allow this action"),
            [SkipErrorsUnsupported] = ("نوع الاستيراد لا يدعم تخطي الأخطاء", "This import type does not support skipping errors"),
            [FileTypeBlocked] = ("نوع الملف غير مسموح", "File type not allowed"),
            [ImportTypeUnknown] = ("نوع الاستيراد غير معروف", "Unknown import type"),
            [TooManyRowsInFile] = ("عدد الصفوف يتجاوز الحد", "Too many rows")
        };

    /// <summary>A module adds its own bilingual messages once, at registration.</summary>
    public static void Register(string code, string messageAr, string messageEn) =>
        Extra[code] = (messageAr, messageEn);

    public static (string Ar, string En) Text(string code) =>
        Messages.TryGetValue(code, out var message) ? message
        : Extra.TryGetValue(code, out var extra) ? extra
        : (code, code);

    public static bool IsKnown(string code) => Messages.ContainsKey(code) || Extra.ContainsKey(code);
}
