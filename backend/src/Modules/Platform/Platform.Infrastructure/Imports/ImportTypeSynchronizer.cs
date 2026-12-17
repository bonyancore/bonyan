using Construction.Platform.Contracts;
using System.Text.Json;
using Construction.Kernel;
using Construction.Platform.Core.Application.Imports;
using Construction.Platform.Core.Domain.Imports;
using Construction.Platform.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Construction.Platform.Infrastructure.Imports;

/// <summary>
/// Keeps <c>platform.import_types</c> in step with the handlers registered in DI (spec 01 §4.10). It is
/// idempotent: a definition that did not change writes nothing, so a restart is silent.
/// </summary>
public sealed class ImportTypeSynchronizer(
    IServiceScopeFactory scopeFactory,
    IClock clock,
    ILogger<ImportTypeSynchronizer> logger) : IHostedService
{
    private readonly IServiceScopeFactory _scopeFactory =
        scopeFactory ?? throw new ArgumentNullException(nameof(scopeFactory));

    private readonly IClock _clock = clock ?? throw new ArgumentNullException(nameof(clock));

    private readonly ILogger<ImportTypeSynchronizer> _logger =
        logger ?? throw new ArgumentNullException(nameof(logger));

    public async Task StartAsync(CancellationToken cancellationToken)
    {
        try
        {
            await SynchronizeAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            // A failed synchronisation must not stop the host: the types already stored stay usable and
            // the next start retries. The failure is logged, never swallowed into a degraded import.
            _logger.LogError(exception, "Import type synchronisation failed.");
        }
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    public async Task<int> SynchronizeAsync(CancellationToken cancellationToken = default)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<PlatformDbContext>();
        var handlers = scope.ServiceProvider.GetServices<IImportTypeHandler>().ToList();
        var now = _clock.UtcNow;

        var existing = await db.ImportTypes.ToListAsync(cancellationToken).ConfigureAwait(false);
        var changed = 0;

        foreach (var handler in handlers)
        {
            var columns = JsonSerializer.Serialize(handler.Columns.Select(column => new
            {
                key = column.Key,
                label_ar = column.LabelAr,
                label_en = column.LabelEn,
                type = column.Type.ToString().ToLowerInvariant(),
                required = column.Required,
                aliases = column.Aliases ?? [],
                example = column.Example
            }));

            var row = existing.FirstOrDefault(type =>
                string.Equals(type.Code, handler.Code, StringComparison.Ordinal));

            if (row is null)
            {
                db.ImportTypes.Add(ImportType.Create(
                    handler.Code,
                    handler.OwnerModule,
                    handler.NameAr,
                    handler.NameEn,
                    handler.PermissionCode,
                    columns,
                    handler.SupportsSkipErrors,
                    handler.MaxRows,
                    handler.RequiresSecondVerification,
                    now));
                changed++;
                continue;
            }

            if (row.Sync(
                    handler.OwnerModule,
                    handler.NameAr,
                    handler.NameEn,
                    handler.PermissionCode,
                    columns,
                    handler.SupportsSkipErrors,
                    handler.MaxRows,
                    handler.RequiresSecondVerification,
                    now))
            {
                changed++;
            }
        }

        if (changed > 0)
        {
            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }

        return changed;
    }
}
