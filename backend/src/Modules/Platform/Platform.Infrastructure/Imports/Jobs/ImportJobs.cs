using Construction.Platform.Contracts;
using Construction.Kernel;
using Construction.Platform.Contracts.Jobs;
using Construction.Platform.Core.Application.Imports;
using Microsoft.Extensions.DependencyInjection;

namespace Construction.Platform.Infrastructure.Imports.Jobs;

/// <summary>
/// <c>platform_import_parse</c> (PLT-210): every minute, for the tenant the runner selected, parse the
/// batches waiting in <c>uploaded</c>. D-210-1: parsing always runs here, never inside the request, so
/// <c>POST /imports</c> answers 202.
/// </summary>
public sealed class ImportParseJob(IServiceScopeFactory scopeFactory) : IJob
{
    private readonly IServiceScopeFactory _scopeFactory =
        scopeFactory ?? throw new ArgumentNullException(nameof(scopeFactory));

    public string ModuleCode => "platform";

    public string JobName => "platform_import_parse";

    public string Queue => JobQueues.Default;

    public TimeSpan Timeout => TimeSpan.FromMinutes(5);

    public string? Cron => "* * * * *";

    public async Task RunAsync(JobContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);

        await using var scope = _scopeFactory.CreateAsyncScope();
        var imports = scope.ServiceProvider.GetRequiredService<IImportService>();
        await imports.ParsePendingAsync(cancellationToken).ConfigureAwait(false);
    }
}

/// <summary>
/// <c>platform_import_purge</c> (PLT-210): removes the parsed rows of batches committed more than 90
/// days ago. The source file and the batch record survive (spec 01 §4.10 retention).
/// </summary>
public sealed class ImportPurgeJob(IServiceScopeFactory scopeFactory, IClock clock) : IJob
{
    private readonly IServiceScopeFactory _scopeFactory =
        scopeFactory ?? throw new ArgumentNullException(nameof(scopeFactory));

    private readonly IClock _clock = clock ?? throw new ArgumentNullException(nameof(clock));

    public string ModuleCode => "platform";

    public string JobName => "platform_import_purge";

    public string Queue => JobQueues.Default;

    public TimeSpan Timeout => TimeSpan.FromMinutes(10);

    public string? Cron => "0 2 * * *";

    public async Task RunAsync(JobContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);

        await using var scope = _scopeFactory.CreateAsyncScope();
        var imports = scope.ServiceProvider.GetRequiredService<IImportService>();
        await imports.PurgeExpiredRowsAsync(_clock.UtcNow, cancellationToken).ConfigureAwait(false);
    }
}
