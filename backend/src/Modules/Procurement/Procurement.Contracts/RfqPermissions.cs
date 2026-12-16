namespace Construction.Procurement.Contracts;

public static class RfqPermissions
{
    public const string View = "procurement.rfq.view";
    public const string Create = "procurement.rfq.create";
    public const string Invite = "procurement.rfq.invite";
    public const string CaptureQuote = "procurement.rfq.quote.capture";
    public const string CaptureLateQuote = "procurement.rfq.quote.capture_late";
    public const string Close = "procurement.rfq.close";
    public const string Award = "procurement.rfq.award";
    public const string Cancel = "procurement.rfq.cancel";
}
