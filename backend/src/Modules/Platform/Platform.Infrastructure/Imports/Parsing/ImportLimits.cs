namespace Construction.Platform.Infrastructure.Imports.Parsing;

/// <summary>
/// Hard limits for a hostile file (plan §5.4 security). Every one of them is enforced while streaming,
/// so a zip bomb is aborted on the entry header rather than after decompression.
/// </summary>
public sealed record ImportLimits(
    long MaxCompressedBytes = 25L * 1024 * 1024,
    long MaxUncompressedBytes = 200L * 1024 * 1024,
    int MaxEntries = 1_000,
    int MaxColumns = 200,
    int MaxCellLength = 32_767,
    int DefaultMaxRows = 20_000)
{
    public static ImportLimits Default { get; } = new();

    /// <summary>Per-entry expansion ratio (uncompressed / compressed).</summary>
    public double MaxEntryRatio { get; init; } = 100d;
}

/// <summary>The supervised read of a source file must stop here; mapped to a 422 with a stable code.</summary>
public sealed class ImportFileRejectedException(string code, string message) : Exception(message)
{
    public string Code { get; } = code;
}
