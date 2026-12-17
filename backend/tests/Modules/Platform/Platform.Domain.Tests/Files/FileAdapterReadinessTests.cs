using Construction.Platform.Core.Application.Files;
using Construction.Platform.Infrastructure.Files;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Xunit;

namespace Construction.Platform.Domain.Tests.Files;

/// <summary>
/// PLT-207: a non-Development host must refuse to start while object storage, the malware scanner or
/// the file access checker is still a fail-closed placeholder.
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
    public void NonDevelopment_AllowsConfiguredAdapters()
    {
        Assert.True(FileAdapterReadinessRule.IsReady(
            new StubEnvironment(Environments.Staging),
            new InMemoryObjectStorage(),
            RealScanner,
            new AllowAllFileAccessChecker()));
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
