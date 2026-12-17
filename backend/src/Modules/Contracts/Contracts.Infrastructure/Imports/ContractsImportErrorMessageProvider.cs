using Construction.Contracts.Contracts;
using Construction.Platform.Contracts;

namespace Construction.Contracts.Infrastructure.Imports;

/// <summary>
/// Contributes bilingual (Arabic and English) <c>contracts.*</c> error/warning messages to the
/// shared PLT-210 import message catalogue without requiring a <c>Platform.Core</c> dependency.
/// </summary>
public sealed class ContractsImportErrorMessageProvider : IImportErrorMessageProvider
{
    private static readonly IReadOnlyDictionary<string, (string Ar, string En)> Map =
        ContractsErrorCodes.Messages.ToDictionary(
            kvp => kvp.Key,
            kvp => (kvp.Value.Ar, kvp.Value.En),
            StringComparer.Ordinal);

    public IReadOnlyDictionary<string, (string Ar, string En)> Messages => Map;
}
