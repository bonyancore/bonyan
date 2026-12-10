using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using Construction.Kernel;
using Construction.Platform.Contracts;
using Construction.Platform.Contracts.Operators;
using Construction.Platform.Core.Application.Operators;
using Construction.Platform.Core.Domain.Identity;
using Construction.Platform.Core.Domain.Operators;
using Construction.Platform.Infrastructure.Identity;
using Construction.Platform.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;

namespace Construction.Platform.Infrastructure.Operators;

public static class OperatorJwtDefaults
{
    public const string Scheme = "OperatorBearer";
    public const string Audience = "operator";
    public const string PolicyPrefix = "OperatorPermission:";
}

public sealed class OperatorAuthService : IOperatorAuthService
{
    private readonly PlatformDbContext _db;
    private readonly IPasswordHasher _passwordHasher;
    private readonly TotpService _totpService;
    private readonly IClock _clock;
    private readonly IdentityOptions _identityOptions;
    private readonly IOptions<OperatorMfaOptions> _mfaOptions;
    private readonly IHostEnvironment? _environment;

    public OperatorAuthService(
        PlatformDbContext db,
        IPasswordHasher passwordHasher,
        TotpService totpService,
        IClock clock,
        IOptions<IdentityOptions> identityOptions,
        IOptions<OperatorMfaOptions> mfaOptions,
        IHostEnvironment? environment = null)
    {
        _db = db;
        _passwordHasher = passwordHasher;
        _totpService = totpService;
        _clock = clock;
        _identityOptions = identityOptions.Value;
        _mfaOptions = mfaOptions;
        _environment = environment;
    }

    private byte[] GetAes256Key() => _mfaOptions.Value.ResolveAes256Key(_environment);

    public async Task<Result<OperatorMfaEnrollResponse>> EnrollMfaAsync(
        OperatorMfaEnrollRequest request,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(request.Email) || string.IsNullOrWhiteSpace(request.Password))
        {
            return Result.Failure<OperatorMfaEnrollResponse>(
                Error.Unauthorized(PlatformErrorCodes.OperatorInvalidCredentials, PlatformErrorCodes.English(PlatformErrorCodes.OperatorInvalidCredentials)));
        }

        var normalizedEmail = request.Email.Trim().ToLowerInvariant();
        var op = await _db.OperatorUsers
            .FirstOrDefaultAsync(x => x.Email == normalizedEmail, cancellationToken)
            .ConfigureAwait(false);

        if (op is null || op.Status != "active")
        {
            _passwordHasher.VerifyDummy();
            return Result.Failure<OperatorMfaEnrollResponse>(
                Error.Unauthorized(PlatformErrorCodes.OperatorInvalidCredentials, PlatformErrorCodes.English(PlatformErrorCodes.OperatorInvalidCredentials)));
        }

        if (!_passwordHasher.VerifyPassword(request.Password, op.PasswordHash))
        {
            return Result.Failure<OperatorMfaEnrollResponse>(
                Error.Unauthorized(PlatformErrorCodes.OperatorInvalidCredentials, PlatformErrorCodes.English(PlatformErrorCodes.OperatorInvalidCredentials)));
        }

        if (op.MfaEnabled)
        {
            return Result.Failure<OperatorMfaEnrollResponse>(
                Error.Conflict(PlatformErrorCodes.OperatorMfaAlreadyEnrolled, PlatformErrorCodes.English(PlatformErrorCodes.OperatorMfaAlreadyEnrolled)));
        }

        var secret = TotpService.GenerateSecret();
        var encrypted = TotpService.EncryptSecret(secret, GetAes256Key());
        op.SetPendingMfaSecret(encrypted, _clock.UtcNow);

        await _db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        var base32 = TotpService.ToBase32(secret);
        var uri = TotpService.BuildOtpAuthUri(op.Email, base32);

        return Result.Success(new OperatorMfaEnrollResponse(op.Id, op.Email, base32, uri));
    }

    public async Task<Result> ActivateMfaAsync(
        OperatorMfaActivateRequest request,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(request.Email) || string.IsNullOrWhiteSpace(request.Password))
        {
            return Result.Failure(
                Error.Unauthorized(PlatformErrorCodes.OperatorInvalidCredentials, PlatformErrorCodes.English(PlatformErrorCodes.OperatorInvalidCredentials)));
        }

        var normalizedEmail = request.Email.Trim().ToLowerInvariant();
        var op = await _db.OperatorUsers
            .FirstOrDefaultAsync(x => x.Email == normalizedEmail, cancellationToken)
            .ConfigureAwait(false);

        if (op is null || op.Status != "active")
        {
            _passwordHasher.VerifyDummy();
            return Result.Failure(
                Error.Unauthorized(PlatformErrorCodes.OperatorInvalidCredentials, PlatformErrorCodes.English(PlatformErrorCodes.OperatorInvalidCredentials)));
        }

        if (!_passwordHasher.VerifyPassword(request.Password, op.PasswordHash))
        {
            return Result.Failure(
                Error.Unauthorized(PlatformErrorCodes.OperatorInvalidCredentials, PlatformErrorCodes.English(PlatformErrorCodes.OperatorInvalidCredentials)));
        }

        if (op.MfaEnabled)
        {
            return Result.Failure(
                Error.Conflict(PlatformErrorCodes.OperatorMfaAlreadyEnrolled, PlatformErrorCodes.English(PlatformErrorCodes.OperatorMfaAlreadyEnrolled)));
        }

        if (op.MfaSecretEnc is null || op.MfaSecretEnc.Length == 0)
        {
            return Result.Failure(
                Error.Forbidden(PlatformErrorCodes.OperatorMfaNotEnrolled, PlatformErrorCodes.English(PlatformErrorCodes.OperatorMfaNotEnrolled)));
        }

        var secret = TotpService.DecryptSecret(op.MfaSecretEnc, GetAes256Key());
        if (!TotpService.TryVerifyCode(secret, request.TotpCode, _clock.UtcNow, op.MfaLastUsedStep, out var matchedStep))
        {
            return Result.Failure(
                Error.Unauthorized(PlatformErrorCodes.OperatorMfaInvalidCode, PlatformErrorCodes.English(PlatformErrorCodes.OperatorMfaInvalidCode)));
        }

        op.ActivateMfa(matchedStep, _clock.UtcNow);
        await _db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        return Result.Success();
    }

    public async Task<Result<OperatorLoginResponse>> LoginAsync(
        OperatorLoginRequest request,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(request.Email) || string.IsNullOrWhiteSpace(request.Password))
        {
            return Result.Failure<OperatorLoginResponse>(
                Error.Unauthorized(PlatformErrorCodes.OperatorInvalidCredentials, PlatformErrorCodes.English(PlatformErrorCodes.OperatorInvalidCredentials)));
        }

        var normalizedEmail = request.Email.Trim().ToLowerInvariant();
        var op = await _db.OperatorUsers
            .FirstOrDefaultAsync(x => x.Email == normalizedEmail, cancellationToken)
            .ConfigureAwait(false);

        if (op is null || op.Status != "active")
        {
            _passwordHasher.VerifyDummy();
            return Result.Failure<OperatorLoginResponse>(
                Error.Unauthorized(PlatformErrorCodes.OperatorInvalidCredentials, PlatformErrorCodes.English(PlatformErrorCodes.OperatorInvalidCredentials)));
        }

        if (!_passwordHasher.VerifyPassword(request.Password, op.PasswordHash))
        {
            return Result.Failure<OperatorLoginResponse>(
                Error.Unauthorized(PlatformErrorCodes.OperatorInvalidCredentials, PlatformErrorCodes.English(PlatformErrorCodes.OperatorInvalidCredentials)));
        }

        if (!op.MfaEnabled || op.MfaSecretEnc is null || op.MfaSecretEnc.Length == 0)
        {
            return Result.Failure<OperatorLoginResponse>(
                Error.Forbidden(PlatformErrorCodes.OperatorMfaNotEnrolled, PlatformErrorCodes.English(PlatformErrorCodes.OperatorMfaNotEnrolled)));
        }

        var secret = TotpService.DecryptSecret(op.MfaSecretEnc, GetAes256Key());
        if (!TotpService.TryVerifyCode(secret, request.TotpCode, _clock.UtcNow, op.MfaLastUsedStep, out var matchedStep))
        {
            return Result.Failure<OperatorLoginResponse>(
                Error.Unauthorized(PlatformErrorCodes.OperatorMfaInvalidCode, PlatformErrorCodes.English(PlatformErrorCodes.OperatorMfaInvalidCode)));
        }

        op.RecordMfaStepUsed(matchedStep, _clock.UtcNow);
        await _db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        var roles = await _db.OperatorRoleAssignments
            .AsNoTracking()
            .Where(r => r.OperatorUserId == op.Id)
            .Select(r => r.RoleCode)
            .OrderBy(r => r)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        var permissions = OperatorPermissionCatalog.GetPermissionsForRoles(roles);

        var now = _clock.UtcNow.UtcDateTime;
        var expires = now.AddMinutes(_identityOptions.AccessTokenExpirationMinutes);

        var claims = new List<Claim>
        {
            new(JwtRegisteredClaimNames.Sub, op.Id.ToString()),
            new(JwtRegisteredClaimNames.Email, op.Email),
            new(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString()),
            new("amr", "mfa"),
            new("actor_type", "operator")
        };

        foreach (var role in roles)
        {
            claims.Add(new Claim(ClaimTypes.Role, role));
        }

        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(_identityOptions.JwtSigningKey));
        var creds = new SigningCredentials(key, SecurityAlgorithms.HmacSha256);

        var token = new JwtSecurityToken(
            issuer: _identityOptions.Issuer,
            audience: OperatorJwtDefaults.Audience,
            claims: claims,
            notBefore: now,
            expires: expires,
            signingCredentials: creds);

        var jwt = new JwtSecurityTokenHandler().WriteToken(token);

        return Result.Success(new OperatorLoginResponse(
            AccessToken: jwt,
            ExpiresInSeconds: _identityOptions.AccessTokenExpirationMinutes * 60,
            OperatorId: op.Id,
            Email: op.Email,
            Roles: roles,
            Permissions: permissions));
    }
}
