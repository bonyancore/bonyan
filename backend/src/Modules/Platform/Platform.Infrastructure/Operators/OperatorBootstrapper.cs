using Construction.Kernel;
using Construction.Platform.Core.Domain.Identity;
using Construction.Platform.Core.Domain.Operators;
using Construction.Platform.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Construction.Platform.Infrastructure.Operators;

public interface IOperatorBootstrapper
{
    Task<bool> EnsureInitialSuperAdminAsync(CancellationToken cancellationToken = default);
}

/// <summary>
/// Idempotently seeds the first <c>super_admin</c> operator when <c>OperatorBootstrap</c> is configured.
/// Protected by a PostgreSQL transaction advisory lock; becomes a strict no-op once any <c>super_admin</c> exists.
/// </summary>
public sealed class OperatorBootstrapper(
    PlatformDbContext db,
    IPasswordHasher passwordHasher,
    IClock clock,
    IOptions<OperatorBootstrapOptions> options,
    ILogger<OperatorBootstrapper> logger)
    : IOperatorBootstrapper
{
    private const long BootstrapAdvisoryLockKey = 710_111_001L;

    public async Task<bool> EnsureInitialSuperAdminAsync(CancellationToken cancellationToken = default)
    {
        var cfg = options.Value;
        if (!cfg.IsConfigured)
        {
            return false;
        }

        await using var tx = await db.Database.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        await db.Database.ExecuteSqlRawAsync(
            "SELECT pg_advisory_xact_lock({0});",
            [BootstrapAdvisoryLockKey],
            cancellationToken).ConfigureAwait(false);

        var superAdminExists = await db.OperatorRoleAssignments
            .AsNoTracking()
            .AnyAsync(r => r.RoleCode == OperatorPermissionCatalog.RoleSuperAdmin, cancellationToken)
            .ConfigureAwait(false);

        if (superAdminExists)
        {
            await tx.CommitAsync(cancellationToken).ConfigureAwait(false);
            return false;
        }

        var now = clock.UtcNow;
        var normalizedEmail = cfg.Email.Trim().ToLowerInvariant();
        var existingUser = await db.OperatorUsers
            .FirstOrDefaultAsync(u => u.Email == normalizedEmail, cancellationToken)
            .ConfigureAwait(false);

        Guid operatorId;
        if (existingUser is null)
        {
            operatorId = Guid.CreateVersion7();
            var hash = passwordHasher.HashPassword(cfg.InitialPassword);
            var op = OperatorUser.Create(
                operatorId,
                normalizedEmail,
                cfg.FullNameAr,
                cfg.FullNameEn,
                hash,
                now);
            db.OperatorUsers.Add(op);
        }
        else
        {
            operatorId = existingUser.Id;
        }

        db.OperatorRoleAssignments.Add(
            OperatorRoleAssignment.Create(operatorId, OperatorPermissionCatalog.RoleSuperAdmin, now));

        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        await tx.CommitAsync(cancellationToken).ConfigureAwait(false);

        if (logger.IsEnabled(LogLevel.Information))
        {
            logger.LogInformation("Bootstrapped initial super_admin operator {OperatorId} ({Email}).", operatorId, normalizedEmail);
        }
        return true;
    }
}

public sealed class OperatorBootstrapHostedService(
    IServiceScopeFactory scopeFactory,
    IOptions<OperatorBootstrapOptions> options,
    ILogger<OperatorBootstrapHostedService> logger)
    : IHostedService
{
    public async Task StartAsync(CancellationToken cancellationToken)
    {
        if (!options.Value.IsConfigured)
        {
            return;
        }

        try
        {
            using var scope = scopeFactory.CreateScope();
            var bootstrapper = scope.ServiceProvider.GetRequiredService<IOperatorBootstrapper>();
            await bootstrapper.EnsureInitialSuperAdminAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Operator bootstrap skipped or deferred at startup.");
        }
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
