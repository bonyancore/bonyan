using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Security.Claims;
using System.Text;
using Construction.Api.Users;
using Construction.Kernel.Users;
using Construction.Platform.Infrastructure.Operators;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using Xunit;

namespace Construction.Api.Tests;

public sealed class ClaimsPrincipalUserContextTests
{
    private sealed class FakeHttpContextAccessor : IHttpContextAccessor
    {
        public HttpContext? HttpContext { get; set; }
    }

    [Fact]
    public void HttpContext_IsNull_ReturnsUnauthenticatedAndNullUserId()
    {
        var sut = new ClaimsPrincipalUserContext(new FakeHttpContextAccessor { HttpContext = null });

        Assert.False(sut.IsAuthenticated);
        Assert.Null(sut.UserId);
    }

    [Fact]
    public void User_IsUnauthenticated_EvenWithValidSubClaim_ReturnsUnauthenticatedAndNullUserId()
    {
        var userId = Guid.NewGuid();
        var identity = new ClaimsIdentity([new Claim("sub", userId.ToString())]); // unauthenticated
        var httpContext = new DefaultHttpContext { User = new ClaimsPrincipal(identity) };
        var sut = new ClaimsPrincipalUserContext(new FakeHttpContextAccessor { HttpContext = httpContext });

        Assert.False(sut.IsAuthenticated);
        Assert.Null(sut.UserId);
    }

    [Fact]
    public void User_AuthenticatedWithValidSub_ReturnsAuthenticatedAndUserId()
    {
        var userId = Guid.NewGuid();
        var identity = new ClaimsIdentity([new Claim("sub", userId.ToString())], authenticationType: "Bearer");
        var httpContext = new DefaultHttpContext { User = new ClaimsPrincipal(identity) };
        var sut = new ClaimsPrincipalUserContext(new FakeHttpContextAccessor { HttpContext = httpContext });

        Assert.True(sut.IsAuthenticated);
        Assert.Equal(userId, sut.UserId);
    }

    [Fact]
    public void User_AuthenticatedWithNameIdentifierFallback_ReturnsAuthenticatedAndUserId()
    {
        var userId = Guid.NewGuid();
        var identity = new ClaimsIdentity(
            [new Claim(ClaimTypes.NameIdentifier, userId.ToString())],
            authenticationType: "Test");
        var httpContext = new DefaultHttpContext { User = new ClaimsPrincipal(identity) };
        var sut = new ClaimsPrincipalUserContext(new FakeHttpContextAccessor { HttpContext = httpContext });

        Assert.True(sut.IsAuthenticated);
        Assert.Equal(userId, sut.UserId);
    }

    [Fact]
    public void User_AuthenticatedWithMatchingSubAndNameIdentifier_ReturnsUserId()
    {
        var userId = Guid.NewGuid();
        var identity = new ClaimsIdentity(
            [
                new Claim("sub", userId.ToString()),
                new Claim(ClaimTypes.NameIdentifier, userId.ToString())
            ],
            authenticationType: "PlatformDev");
        var httpContext = new DefaultHttpContext { User = new ClaimsPrincipal(identity) };
        var sut = new ClaimsPrincipalUserContext(new FakeHttpContextAccessor { HttpContext = httpContext });

        Assert.True(sut.IsAuthenticated);
        Assert.Equal(userId, sut.UserId);
    }

    [Fact]
    public void User_AuthenticatedMissingSubjectClaim_ThrowsInvalidOperationException()
    {
        var identity = new ClaimsIdentity([new Claim("tid", Guid.NewGuid().ToString())], authenticationType: "Bearer");
        var httpContext = new DefaultHttpContext { User = new ClaimsPrincipal(identity) };
        var sut = new ClaimsPrincipalUserContext(new FakeHttpContextAccessor { HttpContext = httpContext });

        Assert.Throws<InvalidOperationException>(() => sut.IsAuthenticated);
        Assert.Throws<InvalidOperationException>(() => sut.UserId);
    }

    [Fact]
    public void User_AuthenticatedMalformedSubjectClaim_ThrowsInvalidOperationException()
    {
        var identity = new ClaimsIdentity([new Claim("sub", "not-a-guid")], authenticationType: "Bearer");
        var httpContext = new DefaultHttpContext { User = new ClaimsPrincipal(identity) };
        var sut = new ClaimsPrincipalUserContext(new FakeHttpContextAccessor { HttpContext = httpContext });

        Assert.Throws<InvalidOperationException>(() => sut.IsAuthenticated);
        Assert.Throws<InvalidOperationException>(() => sut.UserId);
    }

    [Fact]
    public void User_AuthenticatedEmptyGuidSubjectClaim_ThrowsInvalidOperationException()
    {
        var identity = new ClaimsIdentity([new Claim("sub", Guid.Empty.ToString())], authenticationType: "Bearer");
        var httpContext = new DefaultHttpContext { User = new ClaimsPrincipal(identity) };
        var sut = new ClaimsPrincipalUserContext(new FakeHttpContextAccessor { HttpContext = httpContext });

        Assert.Throws<InvalidOperationException>(() => sut.IsAuthenticated);
        Assert.Throws<InvalidOperationException>(() => sut.UserId);
    }

    [Fact]
    public void User_AuthenticatedMultipleSubClaims_ThrowsInvalidOperationException()
    {
        var identity = new ClaimsIdentity(
            [
                new Claim("sub", Guid.NewGuid().ToString()),
                new Claim("sub", Guid.NewGuid().ToString())
            ],
            authenticationType: "Bearer");
        var httpContext = new DefaultHttpContext { User = new ClaimsPrincipal(identity) };
        var sut = new ClaimsPrincipalUserContext(new FakeHttpContextAccessor { HttpContext = httpContext });

        Assert.Throws<InvalidOperationException>(() => sut.IsAuthenticated);
        Assert.Throws<InvalidOperationException>(() => sut.UserId);
    }

    [Fact]
    public void User_AuthenticatedDuplicateSubWithEmptyClaim_ThrowsInvalidOperationException()
    {
        var identity = new ClaimsIdentity(
            [
                new Claim("sub", Guid.NewGuid().ToString()),
                new Claim("sub", string.Empty)
            ],
            authenticationType: "Bearer");
        var httpContext = new DefaultHttpContext { User = new ClaimsPrincipal(identity) };
        var sut = new ClaimsPrincipalUserContext(new FakeHttpContextAccessor { HttpContext = httpContext });

        Assert.Throws<InvalidOperationException>(() => sut.IsAuthenticated);
        Assert.Throws<InvalidOperationException>(() => sut.UserId);
    }

    [Fact]
    public void User_AuthenticatedConflictingSubAndNameIdentifier_ThrowsInvalidOperationException()
    {
        var identity = new ClaimsIdentity(
            [
                new Claim("sub", Guid.NewGuid().ToString()),
                new Claim(ClaimTypes.NameIdentifier, Guid.NewGuid().ToString())
            ],
            authenticationType: "Bearer");
        var httpContext = new DefaultHttpContext { User = new ClaimsPrincipal(identity) };
        var sut = new ClaimsPrincipalUserContext(new FakeHttpContextAccessor { HttpContext = httpContext });

        Assert.Throws<InvalidOperationException>(() => sut.IsAuthenticated);
        Assert.Throws<InvalidOperationException>(() => sut.UserId);
    }

    [Fact]
    public void OperatorPrincipal_WithActorTypeOperator_IsExcludedFromTenantUserContext()
    {
        var operatorId = Guid.NewGuid();
        var identity = new ClaimsIdentity(
            [
                new Claim("sub", operatorId.ToString()),
                new Claim("actor_type", "operator"),
                new Claim("amr", "mfa")
            ],
            authenticationType: "OperatorBearer");
        var httpContext = new DefaultHttpContext { User = new ClaimsPrincipal(identity) };
        var sut = new ClaimsPrincipalUserContext(new FakeHttpContextAccessor { HttpContext = httpContext });

        Assert.False(sut.IsAuthenticated);
        Assert.Null(sut.UserId);
    }

    [Fact]
    public void OperatorPrincipal_WithOperatorAudienceAndNoTenantClaim_IsExcludedFromTenantUserContext()
    {
        var operatorId = Guid.NewGuid();
        var identity = new ClaimsIdentity(
            [
                new Claim("sub", operatorId.ToString()),
                new Claim("aud", "operator")
            ],
            authenticationType: "OperatorBearer");
        var httpContext = new DefaultHttpContext { User = new ClaimsPrincipal(identity) };
        var sut = new ClaimsPrincipalUserContext(new FakeHttpContextAccessor { HttpContext = httpContext });

        Assert.False(sut.IsAuthenticated);
        Assert.Null(sut.UserId);
    }

    [Fact]
    public void UntrustedActorHeaders_AreIgnored_WhenUnauthenticated()
    {
        var httpContext = new DefaultHttpContext();
        httpContext.Request.Headers["X-User-Id"] = Guid.NewGuid().ToString();
        httpContext.Request.Headers["X-Actor-Id"] = Guid.NewGuid().ToString();
        httpContext.Request.Headers["X-Dev-UserId"] = Guid.NewGuid().ToString();

        var sut = new ClaimsPrincipalUserContext(new FakeHttpContextAccessor { HttpContext = httpContext });

        Assert.False(sut.IsAuthenticated);
        Assert.Null(sut.UserId);
    }

    [Fact]
    public void ApiHost_DiRegistration_ResolvesClaimsPrincipalUserContext_NotNullUserContext()
    {
        using var factory = new UserContextApiFactory();
        using var scope = factory.Services.CreateScope();

        var resolved = scope.ServiceProvider.GetRequiredService<IUserContext>();

        Assert.IsType<ClaimsPrincipalUserContext>(resolved);
        Assert.IsNotType<NullUserContext>(resolved);
    }

    public static IEnumerable<object[]> JwtSubjectValidationCases()
    {
        var validId1 = Guid.NewGuid().ToString();
        var validId2 = Guid.NewGuid().ToString();

        // 1. One valid GUID subject -> succeeds
        yield return [JwtBearerDefaults.AuthenticationScheme, new[] { validId1 }, true];
        yield return [OperatorJwtDefaults.Scheme, new[] { validId1 }, true];

        // 2. Missing subject -> fails
        yield return [JwtBearerDefaults.AuthenticationScheme, Array.Empty<string>(), false];
        yield return [OperatorJwtDefaults.Scheme, Array.Empty<string>(), false];

        // 3. Empty subject -> fails
        yield return [JwtBearerDefaults.AuthenticationScheme, new[] { string.Empty }, false];
        yield return [OperatorJwtDefaults.Scheme, new[] { string.Empty }, false];

        // 4. Whitespace subject -> fails
        yield return [JwtBearerDefaults.AuthenticationScheme, new[] { "   " }, false];
        yield return [OperatorJwtDefaults.Scheme, new[] { "   " }, false];

        // 5. Malformed GUID -> fails
        yield return [JwtBearerDefaults.AuthenticationScheme, new[] { "not-a-guid" }, false];
        yield return [OperatorJwtDefaults.Scheme, new[] { "not-a-guid" }, false];

        // 6. Guid.Empty -> fails
        yield return [JwtBearerDefaults.AuthenticationScheme, new[] { Guid.Empty.ToString() }, false];
        yield return [OperatorJwtDefaults.Scheme, new[] { Guid.Empty.ToString() }, false];

        // 7. Two valid subject claims -> fails
        yield return [JwtBearerDefaults.AuthenticationScheme, new[] { validId1, validId2 }, false];
        yield return [OperatorJwtDefaults.Scheme, new[] { validId1, validId2 }, false];

        // 8. One valid and one empty subject claim -> fails
        yield return [JwtBearerDefaults.AuthenticationScheme, new[] { validId1, string.Empty }, false];
        yield return [OperatorJwtDefaults.Scheme, new[] { validId1, string.Empty }, false];

        // 9. One valid and one malformed subject claim -> fails
        yield return [JwtBearerDefaults.AuthenticationScheme, new[] { validId1, "not-a-guid" }, false];
        yield return [OperatorJwtDefaults.Scheme, new[] { validId1, "not-a-guid" }, false];
    }

    [Theory]
    [MemberData(nameof(JwtSubjectValidationCases))]
    public async Task JwtBearer_ProductionSchemes_ValidateSingleNonEmptyGuidSubject(
        string scheme,
        string[] subValues,
        bool expectedSucceeded)
    {
        using var factory = new UserContextApiFactory();
        using var scope = factory.Services.CreateScope();
        var authService = scope.ServiceProvider.GetRequiredService<IAuthenticationService>();

        var isOperator = string.Equals(scheme, OperatorJwtDefaults.Scheme, StringComparison.Ordinal);
        var claims = new List<Claim>();
        if (isOperator)
        {
            claims.Add(new Claim("actor_type", "operator"));
            claims.Add(new Claim("amr", "mfa"));
        }
        else
        {
            var tenantId = Guid.NewGuid().ToString();
            claims.Add(new Claim("tid", tenantId));
            claims.Add(new Claim("tenant_id", tenantId));
        }

        foreach (var sub in subValues)
        {
            claims.Add(new Claim(JwtRegisteredClaimNames.Sub, sub));
        }

        var audience = isOperator ? OperatorJwtDefaults.Audience : UserContextApiFactory.JwtAudience;
        var token = MintTestJwt(claims, audience);

        var httpContext = new DefaultHttpContext { RequestServices = scope.ServiceProvider };
        httpContext.Request.Headers.Authorization = $"Bearer {token}";

        var result = await authService.AuthenticateAsync(httpContext, scheme);

        Assert.Equal(expectedSucceeded, result.Succeeded);
        if (expectedSucceeded)
        {
            Assert.Equal(subValues[0], result.Principal?.FindFirst(JwtRegisteredClaimNames.Sub)?.Value);
        }
        else if (subValues.Length <= 1)
        {
            var expectedMessage = isOperator
                ? "Invalid or missing operator subject ('sub') claim."
                : "Invalid or missing subject ('sub') claim.";
            Assert.Equal(expectedMessage, result.Failure?.Message);
        }
        else
        {
            // JsonWebTokenHandler rejects multi-value JSON-array 'sub' payloads at decode time (IDX14101)
            // before OnTokenValidated runs; OnTokenValidated itself is additionally verified below.
            Assert.NotNull(result.Failure);
        }
    }

    [Theory]
    [MemberData(nameof(JwtSubjectValidationCases))]
    public async Task JwtBearer_ProductionOnTokenValidatedCallback_EnforcesSingleNonEmptyGuidSubject(
        string scheme,
        string[] subValues,
        bool expectedSucceeded)
    {
        using var factory = new UserContextApiFactory();
        var optionsMonitor = factory.Services.GetRequiredService<IOptionsMonitor<JwtBearerOptions>>();
        var jwtOptions = optionsMonitor.Get(scheme);
        var isOperator = string.Equals(scheme, OperatorJwtDefaults.Scheme, StringComparison.Ordinal);

        var claims = subValues.Select(v => new Claim(JwtRegisteredClaimNames.Sub, v)).ToList();
        var principal = new ClaimsPrincipal(new ClaimsIdentity(claims, scheme));

        var httpContext = new DefaultHttpContext { RequestServices = factory.Services };
        var authScheme = new AuthenticationScheme(scheme, scheme, typeof(JwtBearerHandler));
        var tokenValidatedContext = new TokenValidatedContext(httpContext, authScheme, jwtOptions)
        {
            Principal = principal
        };

        await jwtOptions.Events.OnTokenValidated(tokenValidatedContext);

        var authResult = tokenValidatedContext is { Result: var r } ? r : null;
        if (expectedSucceeded)
        {
            Assert.Null(authResult);
        }
        else
        {
            var expectedMessage = isOperator
                ? "Invalid or missing operator subject ('sub') claim."
                : "Invalid or missing subject ('sub') claim.";
            Assert.NotNull(authResult?.Failure);
            Assert.Equal(expectedMessage, authResult!.Failure!.Message);
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task OperatorBearer_AuthenticatedOperatorJwt_IsExcludedFromClaimsPrincipalUserContext(
        bool includeActorTypeClaim)
    {
        using var factory = new UserContextApiFactory();
        using var scope = factory.Services.CreateScope();
        var authService = scope.ServiceProvider.GetRequiredService<IAuthenticationService>();
        var httpContextAccessor = scope.ServiceProvider.GetRequiredService<IHttpContextAccessor>();

        var operatorId = Guid.NewGuid();
        var claims = new List<Claim>
        {
            new(JwtRegisteredClaimNames.Sub, operatorId.ToString()),
            new("amr", "mfa")
        };
        if (includeActorTypeClaim)
        {
            claims.Add(new Claim("actor_type", "operator"));
        }

        var token = MintTestJwt(claims, audience: OperatorJwtDefaults.Audience);

        var httpContext = new DefaultHttpContext { RequestServices = scope.ServiceProvider };
        httpContext.Request.Headers.Authorization = $"Bearer {token}";

        var result = await authService.AuthenticateAsync(httpContext, OperatorJwtDefaults.Scheme);

        Assert.True(result.Succeeded);
        Assert.NotNull(result.Principal);
        Assert.Equal(operatorId.ToString(), result.Principal!.FindFirst(JwtRegisteredClaimNames.Sub)?.Value);

        httpContext.User = result.Principal;
        httpContextAccessor.HttpContext = httpContext;

        var userContext = scope.ServiceProvider.GetRequiredService<IUserContext>();
        Assert.IsType<ClaimsPrincipalUserContext>(userContext);
        Assert.False(userContext.IsAuthenticated);
        Assert.Null(userContext.UserId);
    }

    [Fact]
    public async Task OperatorBearer_MultiAudienceJwtContainingOperator_ProducesMultipleAudClaimsAndIsExcludedFromTenantUserContext()
    {
        using var factory = new UserContextApiFactory();
        using var scope = factory.Services.CreateScope();
        var authService = scope.ServiceProvider.GetRequiredService<IAuthenticationService>();
        var httpContextAccessor = scope.ServiceProvider.GetRequiredService<IHttpContextAccessor>();

        var operatorId = Guid.NewGuid();
        var claims = new List<Claim>
        {
            new(JwtRegisteredClaimNames.Sub, operatorId.ToString()),
            new("amr", "mfa"),
            new(JwtRegisteredClaimNames.Aud, "secondary-audience"),
            new(JwtRegisteredClaimNames.Aud, OperatorJwtDefaults.Audience)
        };

        // Pass audience: null so JwtSecurityToken preserves the multiple 'aud' claims as a JSON array.
        var token = MintTestJwt(claims, audience: null);

        var httpContext = new DefaultHttpContext { RequestServices = scope.ServiceProvider };
        httpContext.Request.Headers.Authorization = $"Bearer {token}";

        var result = await authService.AuthenticateAsync(httpContext, OperatorJwtDefaults.Scheme);

        Assert.True(result.Succeeded);
        Assert.NotNull(result.Principal);

        // Verify the actual claims representation produced by the production JWT handler for multi-audience tokens.
        var audClaims = result.Principal!.FindAll(JwtRegisteredClaimNames.Aud).Select(c => c.Value).ToList();
        Assert.Equal(2, audClaims.Count);
        Assert.Contains("secondary-audience", audClaims);
        Assert.Contains(OperatorJwtDefaults.Audience, audClaims);
        Assert.Empty(result.Principal.FindAll("tid"));

        httpContext.User = result.Principal;
        httpContextAccessor.HttpContext = httpContext;

        var userContext = scope.ServiceProvider.GetRequiredService<IUserContext>();
        Assert.IsType<ClaimsPrincipalUserContext>(userContext);
        Assert.False(userContext.IsAuthenticated);
        Assert.Null(userContext.UserId);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("not-a-guid")]
    [InlineData("00000000-0000-0000-0000-000000000000")]
    public async Task JwtBearer_HttpPipeline_RejectsInvalidOrMissingSubWith401(string? badSub)
    {
        using var factory = new UserContextApiFactory();
        using var client = factory.CreateClient();

        var tenantId = Guid.NewGuid().ToString();
        var claims = new List<Claim>
        {
            new("tid", tenantId),
            new("tenant_id", tenantId)
        };
        if (badSub is not null)
        {
            claims.Add(new Claim(JwtRegisteredClaimNames.Sub, badSub));
        }

        var token = MintTestJwt(claims, audience: UserContextApiFactory.JwtAudience);
        using var request = new HttpRequestMessage(HttpMethod.Get, "/api/v1/platform/roles");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);

        using var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    private static string MintTestJwt(IEnumerable<Claim> claims, string? audience)
    {
        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(UserContextApiFactory.SigningKey));
        var creds = new SigningCredentials(key, SecurityAlgorithms.HmacSha256);
        var now = new DateTime(2026, 12, 25, 0, 0, 0, DateTimeKind.Utc);

        var token = new JwtSecurityToken(
            issuer: UserContextApiFactory.JwtIssuer,
            audience: audience,
            claims: claims,
            notBefore: now.AddYears(-1),
            expires: now.AddYears(2),
            signingCredentials: creds);

        return new JwtSecurityTokenHandler().WriteToken(token);
    }

    private sealed class UserContextApiFactory : WebApplicationFactory<Program>
    {
        public const string SigningKey = "Plt114TestJwtSigningKeyMustBeAtLeast32BytesLong!!";
        public const string JwtIssuer = "https://plt114.test";
        public const string JwtAudience = "plt114-api";

        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment("Development");
            builder.ConfigureAppConfiguration((_, config) =>
            {
                config.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["ConnectionStrings:Default"] = "Host=localhost;Database=plt114_unit_test;Username=app;Password=test",
                    ["Identity:JwtSigningKey"] = SigningKey,
                    ["Identity:Issuer"] = JwtIssuer,
                    ["Identity:Audience"] = JwtAudience
                });
            });
        }
    }
}

