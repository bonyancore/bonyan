namespace Construction.Cost.Infrastructure.Imports;

/// <summary>
/// A failed Cost rule inside an import chunk. The code is a Cost error code, so the batch records the
/// same message a direct API call would return; throwing rolls the chunk back.
/// </summary>
public sealed class BudgetImportException(string code) : Exception(code)
{
    public string Code { get; } = code;
}
