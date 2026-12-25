using System.ComponentModel.DataAnnotations;
using Construction.Platform.Core.Domain.Files;

namespace Construction.Platform.Infrastructure.Files;

/// <summary>
/// Configuration for the ClamAV <c>zINSTREAM</c> TCP scanner adapter (<see cref="ClamAvFileScanner"/>).
/// Enabled when <c>Files:Scanner:Provider</c> is set to <c>ClamAV</c>.
/// </summary>
public sealed class ClamAvOptions
{
    public const string SectionName = "Files:ClamAV";
    public const string ProviderSectionKey = "Files:Scanner:Provider";
    public const string ProviderName = "ClamAV";

    [Required]
    public string Host { get; set; } = string.Empty;

    [Range(1, 65535)]
    public int Port { get; set; } = 3310;

    [Range(1, 300)]
    public int TimeoutSeconds { get; set; } = 30;

    [Range(1, long.MaxValue)]
    public long MaxStreamBytes { get; set; } = FilePolicy.DrawingMaxBytes;

    [Range(1024, 1024 * 1024)]
    public int ChunkSizeBytes { get; set; } = 65536;
}
