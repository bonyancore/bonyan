using Construction.Platform.Core.Application.Files;
using Microsoft.Extensions.Hosting;

namespace Construction.Platform.Infrastructure.Files;

/// <summary>
/// PLT-207 startup readiness marker. Configured from the registered file adapters and validated on
/// start so a non-Development host refuses to start while any file adapter is still fail-closed.
/// </summary>
public sealed class FileAdapterReadiness
{
    public bool Ready { get; set; }
}

public static class FileAdapterReadinessRule
{
    public static bool IsReady(
        IHostEnvironment environment,
        IObjectStorage storage,
        IFileScanner scanner,
        IFileAccessChecker access)
    {
        ArgumentNullException.ThrowIfNull(environment);
        ArgumentNullException.ThrowIfNull(storage);
        ArgumentNullException.ThrowIfNull(scanner);
        ArgumentNullException.ThrowIfNull(access);

        if (environment.IsDevelopment())
        {
            return true;
        }

        // Fail-closed placeholders and Development-only adapters must never report as production-ready.
        // FakeFileAccessChecker silently allows all access and is only registered in Development (Program.cs).
        return storage is not UnavailableObjectStorage
            && scanner is not UnavailableFileScanner
            && access is not DenyAllFileAccessChecker
            && access is not FakeFileAccessChecker;
    }
}
