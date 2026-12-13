namespace Construction.Reporting.Contracts;

public static class ReportingErrorCodes
{
    public const string ProjectNotProjected = "reporting.project_not_projected";

    private static readonly Dictionary<string, (string En, string Ar)> Messages = new(StringComparer.Ordinal)
    {
        [ProjectNotProjected] = ("No report data exists for this project yet.", "لا توجد بيانات تقرير لهذا المشروع بعد.")
    };

    public static string English(string code) => Messages.TryGetValue(code, out var message) ? message.En : code;

    public static string Arabic(string code) => Messages.TryGetValue(code, out var message) ? message.Ar : code;
}
