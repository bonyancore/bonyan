namespace Construction.Platform.Contracts;

/// <summary>
/// Allows modules to contribute bilingual (Arabic/English) import error/warning messages to the
/// shared PLT-210 message catalogue without referencing <c>Platform.Core</c>.
/// </summary>
public interface IImportErrorMessageProvider
{
    IReadOnlyDictionary<string, (string Ar, string En)> Messages { get; }
}
