namespace Construction.Cash.Contracts;

/// <summary>CSH-201 change signals that mark a project's cash forecast as dirty.</summary>
public static class ForecastDirtyReasons
{
    public const string ReceivableCreated = "receivable.created";
    public const string ReceivableReceived = "receivable.received";
    public const string PayablePosted = "payable.posted";
    public const string PayablePlanned = "payable.planned";
    public const string PayablePaid = "payable.paid";
    public const string PayableDisputed = "payable.disputed";
    public const string PayableRestored = "payable.restored";
    public const string PayableReversed = "payable.reversed";
    public const string ForecastSettingsUpdated = "forecast.settings_updated";
}
