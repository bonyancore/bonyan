using System.Data;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Construction.Kernel;
using Construction.Kernel.Identity;
using Construction.Kernel.Tenancy;
using Construction.Platform.Contracts.Identity;
using Construction.Platform.Core.Application.Audit;
using Construction.Platform.Core.Application.Identity;
using Construction.Platform.Core.Domain.Identity;
using Construction.Platform.Core.Domain.Tenancy;
using Construction.Platform.Infrastructure.Audit;
using Construction.Platform.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Construction.Platform.Infrastructure.Identity;

/// <summary>
/// Production implementation of IIdentityService (Spec 01 §3 AuthService, §7.2, BR-PLT-02, BR-PLT-03, BR-PLT-05, BR-PLT-09, BR-PLT-35).
/// </summary>
public sealed class IdentityService : IIdentityService
{
    private readonly PlatformDbContext _dbContext;
    private readonly IPasswordHasher _passwordHasher;
    private readonly ITokenService _tokenService;
    private readonly IdentityOptions _options;
    private readonly AuditOptions _auditOptions;
    private readonly ILogger<IdentityService> _logger;
    private readonly IAuditLog _auditLog;
    private readonly IAuthorizationContext? _authorizationContext;
    private readonly ITenantSetter? _tenantSetter;
    private readonly IPasswordPolicyValidator _passwordPolicyValidator;

    public IdentityService(
        PlatformDbContext dbContext,
        IPasswordHasher passwordHasher,
        ITokenService tokenService,
        IOptions<IdentityOptions> options,
        ILogger<IdentityService> logger,
        IAuditLog auditLog,
        IAuthorizationContext? authorizationContext = null,
        ITenantSetter? tenantSetter = null,
        IOptions<AuditOptions>? auditOptions = null,
        IPasswordPolicyValidator? passwordPolicyValidator = null)
    {
        _dbContext = dbContext ?? throw new ArgumentNullException(nameof(dbContext));
        _passwordHasher = passwordHasher ?? throw new ArgumentNullException(nameof(passwordHasher));
        _tokenService = tokenService ?? throw new ArgumentNullException(nameof(tokenService));
        _options = (options ?? throw new ArgumentNullException(nameof(options))).Value;
        _auditOptions = auditOptions?.Value ?? new AuditOptions();
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        _auditLog = auditLog ?? throw new ArgumentNullException(nameof(auditLog));
        _authorizationContext = authorizationContext;
        _tenantSetter = tenantSetter;
        _passwordPolicyValidator = passwordPolicyValidator ?? new PasswordPolicyValidator(options);
    }

    public async Task<Result<AuthTokenResponse>> LoginAsync(
        LoginRequest request,
        string? ip = null,
        string? userAgent = null,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(request.Email) || string.IsNullOrWhiteSpace(request.Password))
        {
            _passwordHasher.VerifyDummy();
            LogUnknownEmailAttempt(request.Email, ip);
            return Result.Failure<AuthTokenResponse>(new Error("platform.invalid_credentials", "Invalid credentials."));
        }

        var normalizedEmail = request.Email.Trim().ToLowerInvariant();
        var now = DateTimeOffset.UtcNow;

        // 1. Pre-auth user lookup via SECURITY DEFINER function to cross RLS boundary safely
        var lookupUser = await LookupUserForLoginAsync(normalizedEmail, cancellationToken);
        if (lookupUser == null)
        {
            _passwordHasher.VerifyDummy();
            // Partial BR-PLT-35 coverage: unknown email has no tenant_id; platform.audit_log requires NOT NULL tenant_id under RLS.
            // Emit structured security telemetry without persisting a synthetic tenant row.
            LogUnknownEmailAttempt(normalizedEmail, ip);
            return Result.Failure<AuthTokenResponse>(new Error("platform.invalid_credentials", "Invalid credentials."));
        }

        // 2. Open an explicit READ COMMITTED transaction and acquire pessimistic row-level lock on the user record
        var transaction = await _dbContext.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, cancellationToken);
        var commitAttempted = false;
        var committed = false;
        Exception? primaryException = null;

        try
        {
            // Promote ambient tenant context within this explicit transaction
            await SetLocalTenantAsync(lookupUser.TenantId, cancellationToken);
            using var tenantScope = _tenantSetter?.BeginScope(TenantId.From(lookupUser.TenantId));

            // Pessimistic row-lock on user row to serialize concurrent login attempts
            var user = await _dbContext.Users
                .FromSqlInterpolated($"SELECT * FROM platform.users WHERE id = {lookupUser.UserId} FOR UPDATE")
                .IgnoreQueryFilters()
                .FirstOrDefaultAsync(cancellationToken);

            if (user == null)
            {
                await transaction.RollbackAsync(cancellationToken);
                _passwordHasher.VerifyDummy();
                return Result.Failure<AuthTokenResponse>(new Error("platform.invalid_credentials", "Invalid credentials."));
            }

            // 3. Evaluate account lockout
            now = DateTimeOffset.UtcNow;
            if (user.IsLockedOut(now))
            {
                await WriteAuthAuditAsync(
                    user.TenantId.Value,
                    user.Id,
                    action: "login_failed",
                    reason: "account_locked",
                    afterJson: null,
                    ip: ip,
                    userAgent: userAgent,
                    cancellationToken);

                commitAttempted = true;
                await transaction.CommitAsync(cancellationToken);
                committed = true;
                return Result.Failure<AuthTokenResponse>(new Error("platform.account_locked", "Account is locked due to too many failed attempts."));
            }

            // Check if expired lockout can be cleared
            user.ClearExpiredLockout(now);

            // 4. Verify password hash using Argon2id
            var isPasswordValid = !string.IsNullOrWhiteSpace(user.PasswordHash) &&
                                  _passwordHasher.VerifyPassword(request.Password, user.PasswordHash);

            if (!isPasswordValid)
            {
                // Record failure (BR-PLT-03: 5 failures within 15 min locks for 15 min)
                var wasLocked = user.RecordFailedLogin(now);
                await _dbContext.SaveChangesAsync(cancellationToken);

                await WriteAuthAuditAsync(
                    user.TenantId.Value,
                    user.Id,
                    action: "login_failed",
                    reason: wasLocked ? "account_locked" : "invalid_credentials",
                    afterJson: null,
                    ip: ip,
                    userAgent: userAgent,
                    cancellationToken);

                commitAttempted = true;
                await transaction.CommitAsync(cancellationToken);
                committed = true;

                if (wasLocked)
                {
                    return Result.Failure<AuthTokenResponse>(new Error("platform.account_locked", "Account is locked due to too many failed attempts."));
                }

                return Result.Failure<AuthTokenResponse>(new Error("platform.invalid_credentials", "Invalid credentials."));
            }

            // 5. Password is verified: check tenant status (BR-PLT-09: password MUST be verified before 403)
            var tenant = await _dbContext.Tenants
                .AsNoTracking()
                .FirstOrDefaultAsync(t => t.Id == user.TenantId.Value, cancellationToken);

            if (tenant == null || tenant.Status.Equals("suspended", StringComparison.OrdinalIgnoreCase))
            {
                // Persist audit row for suspended tenant login attempt without issuing tokens or mutating user state.
                await WriteAuthAuditAsync(
                    user.TenantId.Value,
                    user.Id,
                    action: "login_failed",
                    reason: "tenant_suspended",
                    afterJson: null,
                    ip: ip,
                    userAgent: userAgent,
                    cancellationToken);

                commitAttempted = true;
                await transaction.CommitAsync(cancellationToken);
                committed = true;
                return Result.Failure<AuthTokenResponse>(new Error("platform.tenant_suspended", "Tenant workspace is suspended."));
            }

            // 6. Successful authentication
            user.RecordSuccessfulLogin(now);

            // Generate Access Token and Refresh Token
            var accessToken = _tokenService.GenerateAccessToken(
                UserId.From(user.Id),
                user.TenantId,
                user.Email,
                roles: Array.Empty<string>(),
                permissions: Array.Empty<string>());

            var rawRefreshToken = _tokenService.GenerateRefreshToken();
            var tokenHash = _tokenService.HashRefreshToken(rawRefreshToken);
            var familyId = Guid.NewGuid();
            var refreshTokenId = Guid.NewGuid();
            var expiresAt = now.AddDays(_options.RefreshTokenExpirationDays);

            var refreshToken = RefreshToken.Create(
                refreshTokenId,
                user.TenantId,
                user.Id,
                familyId,
                tokenHash,
                ClientKind.Web,
                now,
                expiresAt,
                deviceLabel: null,
                ip: ip,
                userAgent: userAgent);

            _dbContext.RefreshTokens.Add(refreshToken);
            await _dbContext.SaveChangesAsync(cancellationToken);

            await WriteAuthAuditAsync(
                user.TenantId.Value,
                user.Id,
                action: "login",
                reason: null,
                afterJson: JsonSerializer.Serialize(new { family_id = familyId }),
                ip: ip,
                userAgent: userAgent,
                cancellationToken);

            commitAttempted = true;
            await transaction.CommitAsync(cancellationToken);
            committed = true;

            return Result.Success(new AuthTokenResponse(
                accessToken,
                rawRefreshToken,
                _options.AccessTokenExpirationMinutes * 60,
                "Bearer"));
        }
        catch (Exception ex)
        {
            primaryException = ex;
            if (!commitAttempted)
            {
                try
                {
                    await transaction.RollbackAsync(CancellationToken.None);
                }
                catch
                {
                    // Preserve primary exception.
                }
            }

            throw;
        }
        finally
        {
            try
            {
                await transaction.DisposeAsync();
            }
            catch when (primaryException is not null || !committed)
            {
            }
        }
    }

    public async Task<Result<AuthTokenResponse>> RefreshTokenAsync(
        string rawRefreshToken,
        string? ip = null,
        string? userAgent = null,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(rawRefreshToken))
        {
            return Result.Failure<AuthTokenResponse>(new Error("platform.invalid_credentials", "Refresh token is required."));
        }

        var tokenHash = _tokenService.HashRefreshToken(rawRefreshToken);
        var now = DateTimeOffset.UtcNow;

        // 1. Open an explicit READ COMMITTED transaction
        var transaction = await _dbContext.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, cancellationToken);
        var commitAttempted = false;
        var committed = false;
        Exception? primaryException = null;

        try
        {
            // 2. Locate and row-lock the refresh token via minimized SECURITY DEFINER function
            var lockedToken = await LocateAndLockRefreshTokenAsync(tokenHash, cancellationToken);
            if (lockedToken == null)
            {
                await transaction.RollbackAsync(cancellationToken);
                return Result.Failure<AuthTokenResponse>(new Error("platform.invalid_credentials", "Invalid refresh token."));
            }

            // Promote tenant context locally within this connection & transaction and establish ambient tenant scope for EF interceptors
            await SetLocalTenantAsync(lockedToken.TenantId, cancellationToken);
            using var tenantScope = _tenantSetter?.BeginScope(TenantId.From(lockedToken.TenantId));

            // 3. Inspect reuse detection: presenting an already-rotated token revokes the entire family (BR-PLT-05)
            if (lockedToken.RotatedAt.HasValue)
            {
                _logger.LogWarning("Refresh token reuse detected for family {FamilyId}. Revoking family.", lockedToken.FamilyId);

                await _dbContext.Database.ExecuteSqlInterpolatedAsync(
                    $"UPDATE platform.refresh_tokens SET revoked_at = {now}, revoke_reason = 'reuse_detected' WHERE family_id = {lockedToken.FamilyId} AND tenant_id = {lockedToken.TenantId} AND revoked_at IS NULL",
                    cancellationToken);

                await WriteAuthAuditAsync(
                    lockedToken.TenantId,
                    lockedToken.UserId,
                    action: "login_failed",
                    reason: "reuse_detected",
                    afterJson: JsonSerializer.Serialize(new { family_id = lockedToken.FamilyId }),
                    ip: ip,
                    userAgent: userAgent,
                    cancellationToken);

                commitAttempted = true;
                await transaction.CommitAsync(cancellationToken);
                committed = true;
                return Result.Failure<AuthTokenResponse>(new Error("platform.token_revoked", "Refresh token has already been used and entire family has been revoked."));
            }

            // 4. Check if revoked or expired
            if (lockedToken.RevokedAt.HasValue)
            {
                await transaction.RollbackAsync(cancellationToken);
                return Result.Failure<AuthTokenResponse>(new Error("platform.token_revoked", "Refresh token has been revoked."));
            }

            if (now >= lockedToken.ExpiresAt)
            {
                await transaction.RollbackAsync(cancellationToken);
                return Result.Failure<AuthTokenResponse>(new Error("platform.token_expired", "Refresh token has expired."));
            }

            // 5. Check user and tenant status
            var user = await _dbContext.Users
                .IgnoreQueryFilters()
                .AsNoTracking()
                .FirstOrDefaultAsync(u => u.Id == lockedToken.UserId && u.TenantId == TenantId.From(lockedToken.TenantId), cancellationToken);

            if (user == null || user.Status != UserStatus.Active)
            {
                await transaction.RollbackAsync(cancellationToken);
                return Result.Failure<AuthTokenResponse>(new Error("platform.invalid_credentials", "User account is not active."));
            }

            var tenant = await _dbContext.Tenants
                .AsNoTracking()
                .FirstOrDefaultAsync(t => t.Id == lockedToken.TenantId, cancellationToken);

            if (tenant == null || tenant.Status.Equals("suspended", StringComparison.OrdinalIgnoreCase))
            {
                await transaction.RollbackAsync(cancellationToken);
                return Result.Failure<AuthTokenResponse>(new Error("platform.tenant_suspended", "Tenant workspace is suspended."));
            }

            // 6. Rotate current token and issue successor
            await _dbContext.Database.ExecuteSqlInterpolatedAsync(
                $"UPDATE platform.refresh_tokens SET rotated_at = {now} WHERE id = {lockedToken.Id} AND tenant_id = {lockedToken.TenantId}",
                cancellationToken);

            var newRawRefreshToken = _tokenService.GenerateRefreshToken();
            var newTokenHash = _tokenService.HashRefreshToken(newRawRefreshToken);
            var newExpiresAt = now.AddDays(_options.RefreshTokenExpirationDays);

            var successorToken = RefreshToken.Create(
                Guid.NewGuid(),
                user.TenantId,
                user.Id,
                lockedToken.FamilyId, // preserve family
                newTokenHash,
                ClientKind.Web,
                now,
                newExpiresAt,
                deviceLabel: null,
                ip: ip,
                userAgent: userAgent);

            _dbContext.RefreshTokens.Add(successorToken);
            await _dbContext.SaveChangesAsync(cancellationToken);

            commitAttempted = true;
            await transaction.CommitAsync(cancellationToken);
            committed = true;

            var newAccessToken = _tokenService.GenerateAccessToken(
                UserId.From(user.Id),
                user.TenantId,
                user.Email,
                roles: Array.Empty<string>(),
                permissions: Array.Empty<string>());

            return Result.Success(new AuthTokenResponse(
                newAccessToken,
                newRawRefreshToken,
                _options.AccessTokenExpirationMinutes * 60,
                "Bearer"));
        }
        catch (Exception ex)
        {
            primaryException = ex;
            if (!commitAttempted)
            {
                try
                {
                    await transaction.RollbackAsync(CancellationToken.None);
                }
                catch
                {
                    // Preserve primary exception.
                }
            }

            throw;
        }
        finally
        {
            try
            {
                await transaction.DisposeAsync();
            }
            catch when (primaryException is not null || !committed)
            {
            }
        }
    }

    public Task<Result> LogoutAsync(
        UserId userId,
        Guid? familyId = null,
        CancellationToken cancellationToken = default)
        => LogoutAsync(userId, tenantId: null, familyId: familyId, ip: null, userAgent: null, cancellationToken: cancellationToken);

    public async Task<Result> LogoutAsync(
        UserId userId,
        TenantId? tenantId,
        Guid? familyId = null,
        string? ip = null,
        string? userAgent = null,
        CancellationToken cancellationToken = default)
    {
        var now = DateTimeOffset.UtcNow;

        if (_dbContext.Database.IsRelational())
        {
            var transaction = await _dbContext.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, cancellationToken);
            var commitAttempted = false;
            var committed = false;
            Exception? primaryException = null;

            try
            {
                if (tenantId.HasValue && tenantId.Value.Value != Guid.Empty)
                {
                    await SetLocalTenantAsync(tenantId.Value.Value, cancellationToken);
                }

                if (familyId.HasValue && familyId.Value != Guid.Empty)
                {
                    // Revoke specific session family
                    await _dbContext.Database.ExecuteSqlInterpolatedAsync(
                        $"UPDATE platform.refresh_tokens SET revoked_at = {now}, revoke_reason = 'logout' WHERE user_id = {userId.Value} AND family_id = {familyId.Value} AND revoked_at IS NULL",
                        cancellationToken);
                }
                else
                {
                    // Revoke all user refresh tokens on logout
                    await _dbContext.Database.ExecuteSqlInterpolatedAsync(
                        $"UPDATE platform.refresh_tokens SET revoked_at = {now}, revoke_reason = 'logout' WHERE user_id = {userId.Value} AND revoked_at IS NULL",
                        cancellationToken);
                }

                if (tenantId.HasValue && tenantId.Value.Value != Guid.Empty)
                {
                    var afterJson = familyId.HasValue && familyId.Value != Guid.Empty
                        ? JsonSerializer.Serialize(new { family_id = familyId.Value })
                        : null;

                    await WriteAuthAuditAsync(
                        tenantId.Value.Value,
                        userId.Value,
                        action: "logout",
                        reason: null,
                        afterJson: afterJson,
                        ip: ip,
                        userAgent: userAgent,
                        cancellationToken);
                }

                commitAttempted = true;
                await transaction.CommitAsync(cancellationToken);
                committed = true;
            }
            catch (Exception ex)
            {
                primaryException = ex;
                if (!commitAttempted)
                {
                    try
                    {
                        await transaction.RollbackAsync(CancellationToken.None);
                    }
                    catch
                    {
                        // Preserve primary exception.
                    }
                }

                throw;
            }
            finally
            {
                try
                {
                    await transaction.DisposeAsync();
                }
                catch when (primaryException is not null || !committed)
                {
                }
            }
        }
        else
        {
            // In-memory or non-relational fallback (unit testing)
            var tokens = await _dbContext.RefreshTokens
                .Where(t => t.UserId == userId.Value && (!familyId.HasValue || t.FamilyId == familyId.Value) && t.RevokedAt == null)
                .ToListAsync(cancellationToken);

            foreach (var token in tokens)
            {
                token.Revoke(RevokeReason.Logout, now);
            }

            await _dbContext.SaveChangesAsync(cancellationToken);
        }

        return Result.Success();
    }

    public async Task<Result<UserProfileResponse>> GetCurrentUserProfileAsync(
        UserId userId,
        TenantId tenantId,
        CancellationToken cancellationToken = default)
    {
        var user = await _dbContext.Users
            .AsNoTracking()
            .FirstOrDefaultAsync(u => u.Id == userId.Value && u.TenantId == tenantId, cancellationToken);

        if (user == null)
        {
            return Result.Failure<UserProfileResponse>(new Error("platform.user_not_found", "User profile not found."));
        }

        var roles = Array.Empty<string>();
        var permissions = Array.Empty<string>();
        if (_authorizationContext is not null)
        {
            var effective = await _authorizationContext.GetEffectiveAuthorizationAsync(
                tenantId.Value,
                userId.Value,
                cancellationToken);
            roles = effective.RoleCodes.ToArray();
            permissions = effective.Permissions.Keys.OrderBy(p => p, StringComparer.Ordinal).ToArray();
        }

        return Result.Success(new UserProfileResponse(
            user.Id,
            user.TenantId.Value,
            user.Email,
            user.FullNameAr,
            user.FullNameEn,
            user.Phone,
            user.JobTitle,
            user.Status.ToString().ToLowerInvariant(),
            user.Locale,
            user.Numerals,
            user.CalendarPref,
            user.TimeZone,
            user.MfaEnabled,
            user.LastLoginAt,
            Roles: roles,
            Permissions: permissions));
    }

    public async Task<Result<AuthTokenResponse>> AcceptInvitationAsync(
        AcceptInvitationRequest request,
        string? ip = null,
        string? userAgent = null,
        CancellationToken cancellationToken = default)
    {
        if (request is null || string.IsNullOrWhiteSpace(request.Token))
        {
            return Result.Failure<AuthTokenResponse>(
                Error.Validation("platform.token_invalid", "The invitation token is invalid, expired, or has already been used."));
        }

        if (string.IsNullOrWhiteSpace(request.Password))
        {
            return Result.Failure<AuthTokenResponse>(
                Error.Validation("platform.password_policy", "Password does not meet the security policy requirements."));
        }

        var tokenHash = UserInvitation.HashToken(request.Token);
        var now = DateTimeOffset.UtcNow;

        var transaction = await _dbContext.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, cancellationToken);
        var commitAttempted = false;
        var committed = false;
        Exception? primaryException = null;

        try
        {
            // Locate and row-lock invitation atomically via SECURITY DEFINER function to prevent concurrent double acceptance.
            var locked = await LocateAndLockInvitationAsync(tokenHash, cancellationToken);
            if (locked is null
                || locked.AcceptedAt.HasValue
                || locked.RevokedAt.HasValue
                || locked.ExpiresAt <= now)
            {
                await transaction.RollbackAsync(cancellationToken);
                return Result.Failure<AuthTokenResponse>(
                    Error.Validation("platform.token_invalid", "The invitation token is invalid, expired, or has already been used."));
            }

            await SetLocalTenantAsync(locked.TenantId, cancellationToken);
            using var tenantScope = _tenantSetter?.BeginScope(TenantId.From(locked.TenantId));

            var tenant = await _dbContext.Tenants
                .AsNoTracking()
                .FirstOrDefaultAsync(t => t.Id == locked.TenantId, cancellationToken);

            if (tenant is null || tenant.Status.Equals("suspended", StringComparison.OrdinalIgnoreCase))
            {
                await transaction.RollbackAsync(cancellationToken);
                return Result.Failure<AuthTokenResponse>(new Error("platform.tenant_suspended", "Tenant workspace is suspended."));
            }

            var user = await _dbContext.Users
                .FromSqlInterpolated($"SELECT * FROM platform.users WHERE id = {locked.UserId} AND tenant_id = {locked.TenantId} FOR UPDATE")
                .IgnoreQueryFilters()
                .FirstOrDefaultAsync(cancellationToken);

            if (user is null || user.Status != UserStatus.Invited)
            {
                await transaction.RollbackAsync(cancellationToken);
                return Result.Failure<AuthTokenResponse>(
                    Error.Validation("platform.token_invalid", "The invitation token is invalid, expired, or has already been used."));
            }

            var effectiveFullNameAr = string.IsNullOrWhiteSpace(request.FullNameAr) ? user.FullNameAr : request.FullNameAr;
            var effectiveFullNameEn = string.IsNullOrWhiteSpace(request.FullNameEn) ? user.FullNameEn : request.FullNameEn;
            var passwordValidation = _passwordPolicyValidator.Validate(
                request.Password,
                user.Email,
                effectiveFullNameAr,
                effectiveFullNameEn);
            if (passwordValidation.IsFailure)
            {
                await transaction.RollbackAsync(cancellationToken);
                return Result.Failure<AuthTokenResponse>(passwordValidation.Error);
            }

            var passwordHash = _passwordHasher.HashPassword(request.Password);
            user.UpdateProfile(request.FullNameAr, request.FullNameEn, request.Phone);
            user.SetPassword(passwordHash, now);
            user.RecordSuccessfulLogin(now);

            await _dbContext.Database.ExecuteSqlInterpolatedAsync(
                $"UPDATE platform.user_invitations SET accepted_at = {now} WHERE id = {locked.Id} AND tenant_id = {locked.TenantId}",
                cancellationToken);

            var accessToken = _tokenService.GenerateAccessToken(
                UserId.From(user.Id),
                user.TenantId,
                user.Email,
                roles: Array.Empty<string>(),
                permissions: Array.Empty<string>());

            var rawRefreshToken = _tokenService.GenerateRefreshToken();
            var refreshHash = _tokenService.HashRefreshToken(rawRefreshToken);
            var familyId = Guid.NewGuid();
            var refreshExpiresAt = now.AddDays(_options.RefreshTokenExpirationDays);

            var refreshToken = RefreshToken.Create(
                Guid.NewGuid(),
                user.TenantId,
                user.Id,
                familyId,
                refreshHash,
                ClientKind.Web,
                now,
                refreshExpiresAt,
                deviceLabel: null,
                ip: ip,
                userAgent: userAgent);

            _dbContext.RefreshTokens.Add(refreshToken);
            await _dbContext.SaveChangesAsync(cancellationToken);

            await WriteAuthAuditAsync(
                user.TenantId.Value,
                user.Id,
                action: "invitation_accepted",
                reason: null,
                afterJson: JsonSerializer.Serialize(new { invitation_id = locked.Id, family_id = familyId }),
                ip: ip,
                userAgent: userAgent,
                cancellationToken);

            commitAttempted = true;
            await transaction.CommitAsync(cancellationToken);
            committed = true;

            var profile = new UserProfileResponse(
                user.Id,
                user.TenantId.Value,
                user.Email,
                user.FullNameAr,
                user.FullNameEn,
                user.Phone,
                user.JobTitle,
                user.Status.ToString().ToLowerInvariant(),
                user.Locale,
                user.Numerals,
                user.CalendarPref,
                user.TimeZone,
                user.MfaEnabled,
                user.LastLoginAt);

            return Result.Success(new AuthTokenResponse(
                accessToken,
                rawRefreshToken,
                _options.AccessTokenExpirationMinutes * 60,
                "Bearer",
                profile));
        }
        catch (Exception ex)
        {
            primaryException = ex;
            if (!commitAttempted)
            {
                try
                {
                    await transaction.RollbackAsync(CancellationToken.None);
                }
                catch
                {
                    // Preserve primary exception.
                }
            }

            throw;
        }
        finally
        {
            try
            {
                await transaction.DisposeAsync();
            }
            catch when (primaryException is not null || !committed)
            {
            }
        }
    }

    private async Task WriteAuthAuditAsync(
        Guid tenantId,
        Guid? userId,
        string action,
        string? reason,
        string? afterJson,
        string? ip,
        string? userAgent,
        CancellationToken ct)
    {
        if (!_dbContext.Database.IsRelational())
        {
            return;
        }

        var currentTx = _dbContext.Database.CurrentTransaction;
        if (currentTx is null)
        {
            return;
        }

        var entry = new AuditEntry(
            TenantId: tenantId,
            UserId: userId,
            EntityType: "user",
            EntityId: userId,
            Action: action,
            Before: null,
            After: afterJson,
            Reason: reason,
            IpAddress: ip,
            CorrelationId: null,
            ModuleCode: "platform",
            ProjectId: null,
            ActorType: "user",
            ChangedFields: null,
            UserAgent: userAgent);

        await _auditLog.WriteAsync(
            _dbContext.Database.GetDbConnection(),
            currentTx.GetDbTransaction(),
            entry,
            ct);
    }

    /// <summary>
    /// Computes a privacy-preserving, domain-separated keyed HMAC-SHA-256 fingerprint for unknown-email
    /// login telemetry so raw emails are never logged and offline dictionary recovery is prevented.
    /// </summary>
    public static string ComputeUnknownEmailFingerprint(string? email, string? secretMaterial)
    {
        if (string.IsNullOrWhiteSpace(email))
        {
            return "empty";
        }

        if (string.IsNullOrWhiteSpace(secretMaterial))
        {
            return "unconfigured";
        }

        var normalized = email.Trim().ToLowerInvariant();
        var derivedKey = SHA256.HashData(
            Encoding.UTF8.GetBytes("bonyan.audit.unknown_email_fingerprint.v1:" + secretMaterial));
        var mac = HMACSHA256.HashData(derivedKey, Encoding.UTF8.GetBytes(normalized));
        return Convert.ToHexString(mac)[..32].ToLowerInvariant();
    }

    private void LogUnknownEmailAttempt(string? email, string? ip)
    {
        var keyMaterial = !string.IsNullOrWhiteSpace(_auditOptions.TelemetryHmacKey)
            ? _auditOptions.TelemetryHmacKey
            : _options.JwtSigningKey;

        var fingerprint = ComputeUnknownEmailFingerprint(email, keyMaterial);

        _logger.LogWarning(
            "Failed login attempt for unknown email (email_hmac={EmailFingerprint}, ip={Ip}). Not written to platform.audit_log because tenant_id is NOT NULL under tenant RLS (partial BR-PLT-35 coverage).",
            fingerprint,
            ip ?? "unknown");
    }

    private async Task SetLocalTenantAsync(Guid tenantId, CancellationToken ct)
    {
        var conn = _dbContext.Database.GetDbConnection();
        if (conn.State != ConnectionState.Open)
        {
            await conn.OpenAsync(ct);
        }

        await using var cmd = conn.CreateCommand();
        cmd.Transaction = _dbContext.Database.CurrentTransaction?.GetDbTransaction();
        cmd.CommandText = "SELECT set_config('app.tenant_id', @t, true)";
        var p = cmd.CreateParameter();
        p.ParameterName = "t";
        p.Value = tenantId.ToString();
        cmd.Parameters.Add(p);
        await cmd.ExecuteNonQueryAsync(ct);
    }

    private async Task<PreAuthUserRecord?> LookupUserForLoginAsync(string email, CancellationToken ct)
    {
        var conn = _dbContext.Database.GetDbConnection();
        if (conn.State != ConnectionState.Open)
        {
            await conn.OpenAsync(ct);
        }

        await using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT id, tenant_id, email, password_hash, status, failed_login_count, locked_until, failed_login_window_started_at FROM platform.lookup_user_for_login(@email)";
        var p = cmd.CreateParameter();
        p.ParameterName = "email";
        p.Value = email;
        cmd.Parameters.Add(p);

        await using var reader = await cmd.ExecuteReaderAsync(ct);
        if (await reader.ReadAsync(ct))
        {
            return new PreAuthUserRecord(
                reader.GetGuid(0),
                reader.GetGuid(1),
                reader.GetString(2),
                reader.IsDBNull(3) ? null : reader.GetString(3),
                reader.GetString(4),
                reader.GetInt32(5),
                reader.IsDBNull(6) ? null : reader.GetDateTime(6),
                reader.IsDBNull(7) ? null : reader.GetDateTime(7));
        }

        return null;
    }

    private async Task<LockedRefreshTokenRecord?> LocateAndLockRefreshTokenAsync(string tokenHash, CancellationToken ct)
    {
        var conn = _dbContext.Database.GetDbConnection();
        if (conn.State != ConnectionState.Open)
        {
            await conn.OpenAsync(ct);
        }

        await using var cmd = conn.CreateCommand();
        cmd.Transaction = _dbContext.Database.CurrentTransaction?.GetDbTransaction();
        cmd.CommandText = "SELECT id, tenant_id, user_id, family_id, expires_at, rotated_at, revoked_at FROM platform.locate_and_lock_refresh_token(@hash)";
        var p = cmd.CreateParameter();
        p.ParameterName = "hash";
        p.Value = tokenHash;
        cmd.Parameters.Add(p);

        await using var reader = await cmd.ExecuteReaderAsync(ct);
        if (await reader.ReadAsync(ct))
        {
            return new LockedRefreshTokenRecord(
                reader.GetGuid(0),
                reader.GetGuid(1),
                reader.GetGuid(2),
                reader.GetGuid(3),
                reader.GetDateTime(4),
                reader.IsDBNull(5) ? null : reader.GetDateTime(5),
                reader.IsDBNull(6) ? null : reader.GetDateTime(6));
        }

        return null;
    }

    private async Task<LockedInvitationRecord?> LocateAndLockInvitationAsync(string tokenHash, CancellationToken ct)
    {
        var conn = _dbContext.Database.GetDbConnection();
        if (conn.State != ConnectionState.Open)
        {
            await conn.OpenAsync(ct);
        }

        await using var cmd = conn.CreateCommand();
        cmd.Transaction = _dbContext.Database.CurrentTransaction?.GetDbTransaction();
        cmd.CommandText = "SELECT id, tenant_id, user_id, expires_at, accepted_at, revoked_at FROM platform.locate_and_lock_invitation(@hash)";
        var p = cmd.CreateParameter();
        p.ParameterName = "hash";
        p.Value = tokenHash;
        cmd.Parameters.Add(p);

        await using var reader = await cmd.ExecuteReaderAsync(ct);
        if (await reader.ReadAsync(ct))
        {
            return new LockedInvitationRecord(
                reader.GetGuid(0),
                reader.GetGuid(1),
                reader.GetGuid(2),
                reader.GetDateTime(3),
                reader.IsDBNull(4) ? null : reader.GetDateTime(4),
                reader.IsDBNull(5) ? null : reader.GetDateTime(5));
        }

        return null;
    }

    private sealed record LockedInvitationRecord(
        Guid Id,
        Guid TenantId,
        Guid UserId,
        DateTimeOffset ExpiresAt,
        DateTimeOffset? AcceptedAt,
        DateTimeOffset? RevokedAt);

    private sealed record PreAuthUserRecord(
        Guid UserId,
        Guid TenantId,
        string Email,
        string? PasswordHash,
        string Status,
        int FailedLoginCount,
        DateTimeOffset? LockedUntil,
        DateTimeOffset? FailedLoginWindowStartedAt);

    private sealed record LockedRefreshTokenRecord(
        Guid Id,
        Guid TenantId,
        Guid UserId,
        Guid FamilyId,
        DateTimeOffset ExpiresAt,
        DateTimeOffset? RotatedAt,
        DateTimeOffset? RevokedAt);
}
