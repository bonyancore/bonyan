using Construction.Platform.Infrastructure.Audit;
using Microsoft.Extensions.Configuration;
using Xunit;

namespace Construction.Platform.Domain.Tests.Audit;

public sealed class AuditBackfillCliTests
{
    [Theory]
    [InlineData("")]
    [InlineData("--environment=Development")]
    public void ParseArgs_NormalWorkerArgs_AreNotTreatedAsBackfill(string argsLine)
    {
        var args = argsLine.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var result = AuditBackfillCli.ParseArgs(args);
        Assert.False(result.IsBackfillCommand);
        Assert.True(result.IsValid);
        Assert.False(result.DryRun);
    }

    [Fact]
    public void ParseArgs_ValidRunAndDryRunFlags_Succeed()
    {
        var runOnly = AuditBackfillCli.ParseArgs(["--run-audit-backfill"]);
        Assert.True(runOnly.IsBackfillCommand);
        Assert.True(runOnly.IsValid);
        Assert.False(runOnly.DryRun);

        var dryRun = AuditBackfillCli.ParseArgs(["--run-audit-backfill", "--dry-run"]);
        Assert.True(dryRun.IsBackfillCommand);
        Assert.True(dryRun.IsValid);
        Assert.True(dryRun.DryRun);
    }

    [Theory]
    [InlineData("--run-audit-backfill --dryrun")]
    [InlineData("--run-audit-backfill --unknown")]
    [InlineData("--run-audit-backfill --run-audit-backfill")]
    [InlineData("--run-audit-backfill --dry-run --dry-run")]
    [InlineData("--dry-run")]
    [InlineData("--run-audit-backfil")]
    public async Task ExecuteAsync_InvalidOrMisspelledArgs_FailsClosedWithExitCode1(string argsLine)
    {
        var args = argsLine.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:Migrations"] = "Host=localhost;Database=construction;Username=postgres;Password=dev",
                ["ConnectionStrings:AuditMigrator"] = "Host=localhost;Database=construction;Username=cc_migrator;Password=dev"
            })
            .Build();

        var invoked = false;
        using var stdout = new StringWriter();
        using var stderr = new StringWriter();

        var exitCode = await AuditBackfillCli.ExecuteAsync(
            args,
            config,
            stdout,
            stderr,
            (_, _, _, _) =>
            {
                invoked = true;
                return Task.FromResult(new AuditBackfillOrchestrationResult("pre", "contract", false, null));
            });

        Assert.Equal(1, exitCode);
        Assert.False(invoked);
        Assert.Contains("ERROR:", stderr.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task ExecuteAsync_MissingMigrationsConnectionString_DoesNotFallbackToDefault()
    {
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:Default"] = "Host=localhost;Database=construction;Username=app;Password=app_dev_pw",
                ["ConnectionStrings:AuditMigrator"] = "Host=localhost;Database=construction;Username=cc_migrator;Password=dev"
            })
            .Build();

        using var stdout = new StringWriter();
        using var stderr = new StringWriter();

        var exitCode = await AuditBackfillCli.ExecuteAsync(
            ["--run-audit-backfill"],
            config,
            stdout,
            stderr,
            (_, _, _, _) => throw new InvalidOperationException("Should not execute"));

        Assert.Equal(1, exitCode);
        Assert.Contains("ConnectionStrings:Migrations", stderr.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task ExecuteAsync_MissingAuditMigratorConnectionString_FailsClosed()
    {
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:Migrations"] = "Host=localhost;Database=construction;Username=postgres;Password=dev"
            })
            .Build();

        using var stdout = new StringWriter();
        using var stderr = new StringWriter();

        var exitCode = await AuditBackfillCli.ExecuteAsync(
            ["--run-audit-backfill"],
            config,
            stdout,
            stderr,
            (_, _, _, _) => throw new InvalidOperationException("Should not execute"));

        Assert.Equal(1, exitCode);
        Assert.Contains("ConnectionStrings:AuditMigrator", stderr.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task ExecuteAsync_ExecutionFailure_ReturnsExitCode1AndSanitizesSecrets()
    {
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:Migrations"] = "Host=localhost;Database=construction;Username=postgres;Password=super_secret_pw",
                ["ConnectionStrings:AuditMigrator"] = "Host=localhost;Database=construction;Username=cc_migrator;Password=mig_secret_pw"
            })
            .Build();

        using var stdout = new StringWriter();
        using var stderr = new StringWriter();

        var exitCode = await AuditBackfillCli.ExecuteAsync(
            ["--run-audit-backfill"],
            config,
            stdout,
            stderr,
            (_, _, _, _) => Task.FromException<AuditBackfillOrchestrationResult>(
                new InvalidOperationException("Connection failed for Username=postgres;Password=super_secret_pw")));

        Assert.Equal(1, exitCode);
        var errorText = stderr.ToString();
        Assert.DoesNotContain("super_secret_pw", errorText, StringComparison.Ordinal);
        Assert.DoesNotContain("mig_secret_pw", errorText, StringComparison.Ordinal);
        Assert.Contains("Password=***", errorText, StringComparison.Ordinal);
    }
}
