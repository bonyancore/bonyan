namespace Construction.Closeout.Contracts;

public static class CloseoutErrorCodes
{
    public const string PunchItemNotFound = "closeout.punch_item_not_found";
    public const string PunchItemInputInvalid = "closeout.punch_item_input_invalid";
    public const string PunchItemAlreadyClosed = "closeout.punch_item_already_closed";
    public const string HandoverInputInvalid = "closeout.handover_input_invalid";

    public static string Arabic(string code) => code switch
    {
        PunchItemNotFound => "بند الملاحظة غير موجود.",
        PunchItemInputInvalid => "بيانات بند الملاحظة غير صحيحة.",
        PunchItemAlreadyClosed => "بند الملاحظة مغلق بالفعل.",
        HandoverInputInvalid => "بيانات حزمة التسليم غير صحيحة.",
        _ => "حدث خطأ في الإغلاق."
    };

    public static string English(string code) => code switch
    {
        PunchItemNotFound => "The punch item was not found.",
        PunchItemInputInvalid => "The punch item input is invalid.",
        PunchItemAlreadyClosed => "The punch item is already closed.",
        HandoverInputInvalid => "The handover package input is invalid.",
        _ => "A closeout error occurred."
    };
}
