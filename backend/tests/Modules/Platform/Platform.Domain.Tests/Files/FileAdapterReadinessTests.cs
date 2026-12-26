using Construction.Kernel.Tenancy;
using Construction.Persistence.Tenancy;
using Construction.Platform.Core.Application.Files;
using Construction.Platform.Infrastructure;
using Construction.Platform.Infrastructure.Files;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using Xunit;

namespace Construction.Platform.Domain.Tests.Files;

/// <summary>
/// PLT-207 / PLT-213 / PLT-218a: a non-Development host must refuse to start while object storage,
/// the malware scanner or the file access checker is still a placeholder or Development-only fake,
/// and DI registration must not introduce captive scoped dependencies.
/// </summary>
public sealed class FileAdapterReadinessTests
{
    private static readonly IFileScanner RealScanner = new DelegateScanner();

    [Fact]
    public void Development_AllowsFailClosedAdapters()
    {
        Assert.True(FileAdapterReadinessRule.IsReady(
            new StubEnvironment(Environments.Development),
            new UnavailableObjectStorage(),
            new UnavailableFileScanner(),
            new DenyAllFileAccessChecker()));
    }

    [Fact]
    public void NonDevelopment_RejectsUnavailableStorage()
    {
        Assert.False(FileAdapterReadinessRule.IsReady(
            new StubEnvironment(Environments.Production),
            new UnavailableObjectStorage(),
            RealScanner,
            new AllowAllFileAccessChecker()));
    }

    [Fact]
    public void NonDevelopment_RejectsUnavailableScanner()
    {
        Assert.False(FileAdapterReadinessRule.IsReady(
            new StubEnvironment(Environments.Production),
            new InMemoryObjectStorage(),
            new UnavailableFileScanner(),
            new AllowAllFileAccessChecker()));
    }

    [Fact]
    public void NonDevelopment_RejectsDenyAllAccessChecker()
    {
        Assert.False(FileAdapterReadinessRule.IsReady(
            new StubEnvironment(Environments.Production),
            new InMemoryObjectStorage(),
            RealScanner,
            new DenyAllFileAccessChecker()));
    }

    [Fact]
    public void NonDevelopment_RejectsFakeAccessChecker()
    {
        Assert.False(FileAdapterReadinessRule.IsReady(
            new StubEnvironment(Environments.Production),
            new InMemoryObjectStorage(),
            RealScanner,
            new FakeFileAccessChecker()));
    }

    [Fact]
    public void NonDevelopment_AllowsConfiguredAdapters()
    {
        Assert.True(FileAdapterReadinessRule.IsReady(
            new StubEnvironment(Environments.Staging),
            new InMemoryObjectStorage(),
            RealScanner,
            new AllowAllFileAccessChecker()));
    }

    [Fact]
    public void NonDevelopment_DIContainer_WithClamAvAndUploadThing_BuildsWithStrictScopeValidationAndIsReady()
    {
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:Default"] = "Host=127.0.0.1;Database=test;Username=app;Password=test",
                ["Identity:JwtSigningKey"] = "0123456789abcdef0123456789abcdef",
                ["Identity:MfaEncryptionKey"] = "0123456789abcdef0123456789abcdef",
                ["Files:UploadThing:ApiKey"] = "sk_live_test",
                ["Files:UploadThing:AppId"] = "app123",
                ["Files:Scanner:Provider"] = "ClamAV",
                ["Files:ClamAV:Host"] = "127.0.0.1",
                ["Files:ClamAV:Port"] = "3310"
            })
            .Build();

        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton<IHostEnvironment>(new StubEnvironment(Environments.Production));
        services.AddSingleton<IConfiguration>(config);
        services.AddScoped<SettableTenantContext>();
        services.AddScoped<ITenantContext>(sp => sp.GetRequiredService<SettableTenantContext>());
        services.AddScoped<ITenantSetter>(sp => sp.GetRequiredService<SettableTenantContext>());
        services.AddPlatformInfrastructure(config);

        using var provider = services.BuildServiceProvider(new ServiceProviderOptions
        {
            ValidateScopes = true,
            ValidateOnBuild = true
        });

        Assert.IsType<UploadThingObjectStorage>(provider.GetRequiredService<IObjectStorage>());
        Assert.IsType<ClamAvFileScanner>(provider.GetRequiredService<IFileScanner>());
        Assert.IsType<PostgresFileAccessChecker>(provider.GetRequiredService<IFileAccessChecker>());

        var readiness = provider.GetRequiredService<IOptions<FileAdapterReadiness>>().Value;
        Assert.True(readiness.Ready);
    }

    [Fact]
    public void NonDevelopment_DIContainer_WithClamAvMissingHost_FailsOptionsValidation()
    {
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:Default"] = "Host=127.0.0.1;Database=test;Username=app;Password=test",
                ["Identity:JwtSigningKey"] = "0123456789abcdef0123456789abcdef",
                ["Identity:MfaEncryptionKey"] = "0123456789abcdef0123456789abcdef",
                ["Files:UploadThing:ApiKey"] = "sk_live_test",
                ["Files:UploadThing:AppId"] = "app123",
                ["Files:Scanner:Provider"] = "ClamAV",
                ["Files:ClamAV:Port"] = "3310"
            })
            .Build();

        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton<IHostEnvironment>(new StubEnvironment(Environments.Production));
        services.AddSingleton<IConfiguration>(config);
        services.AddScoped<SettableTenantContext>();
        services.AddScoped<ITenantContext>(sp => sp.GetRequiredService<SettableTenantContext>());
        services.AddScoped<ITenantSetter>(sp => sp.GetRequiredService<SettableTenantContext>());
        services.AddPlatformInfrastructure(config);

        using var provider = services.BuildServiceProvider(new ServiceProviderOptions
        {
            ValidateScopes = true,
            ValidateOnBuild = true
        });

        Assert.Throws<OptionsValidationException>(() =>
            provider.GetRequiredService<IOptions<ClamAvOptions>>().Value);
    }

    [Fact]
    public void NonDevelopment_DIContainer_WithoutScannerProvider_UsesUnavailableScannerAndIsNotReady()
    {
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:Default"] = "Host=127.0.0.1;Database=test;Username=app;Password=test",
                ["Identity:JwtSigningKey"] = "0123456789abcdef0123456789abcdef",
                ["Identity:MfaEncryptionKey"] = "0123456789abcdef0123456789abcdef",
                ["Files:UploadThing:ApiKey"] = "sk_live_test",
                ["Files:UploadThing:AppId"] = "app123"
            })
            .Build();

        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton<IHostEnvironment>(new StubEnvironment(Environments.Production));
        services.AddSingleton<IConfiguration>(config);
        services.AddScoped<SettableTenantContext>();
        services.AddScoped<ITenantContext>(sp => sp.GetRequiredService<SettableTenantContext>());
        services.AddScoped<ITenantSetter>(sp => sp.GetRequiredService<SettableTenantContext>());
        services.AddPlatformInfrastructure(config);

        using var provider = services.BuildServiceProvider(new ServiceProviderOptions
        {
            ValidateScopes = true,
            ValidateOnBuild = true
        });

        Assert.IsType<UnavailableFileScanner>(provider.GetRequiredService<IFileScanner>());
        Assert.IsType<PostgresFileAccessChecker>(provider.GetRequiredService<IFileAccessChecker>());
        Assert.Throws<OptionsValidationException>(() =>
            provider.GetRequiredService<IOptions<FileAdapterReadiness>>().Value);
    }

    private sealed class StubEnvironment(string name) : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = name;

        public string ApplicationName { get; set; } = "tests";

        public string ContentRootPath { get; set; } = ".";

        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }

    private sealed class DelegateScanner : IFileScanner
    {
        public Task<ScanResult> ScanAsync(Stream content, string detectedContentType, CancellationToken cancellationToken = default) =>
            Task.FromResult(new ScanResult(ScanVerdict.Clean, detectedContentType, null));
    }

    private sealed class AllowAllFileAccessChecker : IFileAccessChecker
    {
        public Task<bool> CanReadLinkedRecordAsync(
            Guid tenantId, string entityType, Guid entityId, Guid userId, CancellationToken cancellationToken = default) =>
            Task.FromResult(true);
    }
}
