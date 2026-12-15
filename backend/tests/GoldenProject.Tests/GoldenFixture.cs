using System.Data.Common;
using Construction.Cash.Infrastructure.Persistence;
using Construction.Core.Infrastructure.Persistence;
using Construction.Cost.Infrastructure.Persistence;
using Construction.Docs.Infrastructure.Persistence;
using Construction.GoldenProject.Tests.Seed;
using Construction.Messaging;
using Construction.Persistence.Tenancy;
using Construction.Persistence.Interceptors;
using Construction.Planning.Infrastructure.Persistence;
using Construction.Platform.Core.Application.Files;
using Construction.Platform.Infrastructure;
using Construction.Platform.Infrastructure.Persistence;
using Construction.Procurement.Infrastructure.Persistence;
using Construction.Reporting.Infrastructure.Persistence;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Npgsql;
using Testcontainers.PostgreSql;
using Xunit;

namespace Construction.GoldenProject.Tests;

/// <summary>
/// One PostgreSQL container, provisioned like a real environment (deploy/docker/initdb roles and
/// schemas, then every module's migrations), one API host on top of it and one seeded golden tenant.
/// </summary>
public sealed class GoldenFixture : IAsyncLifetime
{
    private PostgreSqlContainer? _container;
    private WebApplicationFactory<Program>? _factory;

    public static bool Enabled => string.Equals(
        Environment.GetEnvironmentVariable("INTEGRATION_TESTS_ENABLED"),
        "true",
        StringComparison.OrdinalIgnoreCase);

    public WebApplicationFactory<Program> Factory =>
        _factory ?? throw new InvalidOperationException("The golden host is not running.");

    public string AdminConnectionString => _container!.GetConnectionString();

    public GoldenTenant Tenant { get; private set; } = null!;

    public async Task InitializeAsync()
    {
        if (!Enabled)
        {
            return;
        }

        _container = new PostgreSqlBuilder("postgres:17-alpine")
            .WithDatabase("construction_golden")
            .WithUsername("postgres")
            .WithPassword("postgres_dev")
            .Build();
        await _container.StartAsync();

        await ExecuteAsync(await File.ReadAllTextAsync(RepositoryFile("deploy/docker/initdb/01-roles-schemas.sql")));
        await MigrateAsync();

        // Extensions were created after the first connections loaded their type catalogue.
        NpgsqlConnection.ClearAllPools();

        _factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Development");
            builder.ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(
                new Dictionary<string, string?>
                {
                    ["ConnectionStrings:Default"] = ConnectionAs("app", "app_dev_pw"),
                    ["ConnectionStrings:OutboxDispatcher"] = ConnectionAs("cc_outbox_dispatcher", "dispatcher_dev_pw"),
                    ["CoreApi:BaseAddress"] = "http://localhost",
                    ["Logging:LogLevel:Default"] = "Error"
                }));

            // The API host does not dispatch events. The Worker's registrations (consumer registry and
            // outbox repository) are added so the tests can drain the outbox deterministically, and the
            // Development in-memory processed-event store is replaced by the Worker's PostgreSQL one,
            // because consumers write inside its transaction.
            builder.ConfigureTestServices(services =>
            {
                var configuration = new ConfigurationBuilder()
                    .AddInMemoryCollection(new Dictionary<string, string?>
                    {
                        ["ConnectionStrings:Default"] = ConnectionAs("app", "app_dev_pw"),
                        ["Modules:Reporting"] = "true"
                    })
                    .Build();
                services.AddPlatformWorkerJobs(configuration, allowInMemoryStores: true);
                services.RemoveAll<IProcessedEventStore>();
                services.AddSingleton<IProcessedEventStore>(_ => new DbProcessedEventStore(
                    _ => Task.FromResult<DbConnection>(new NpgsqlConnection(ConnectionAs("app", "app_dev_pw"))),
                    transactionBegun: SingleContextTransactionGuardInterceptor.ForgetPreviousOwner));
                services.AddHttpClient("procurement.core_party_api")
                    .ConfigurePrimaryHttpMessageHandler(sp =>
                        sp.GetRequiredService<Microsoft.AspNetCore.Hosting.Server.IServer>() is Microsoft.AspNetCore.TestHost.TestServer ts
                            ? ts.CreateHandler()
                            : new HttpClientHandler());
                services.RemoveAll<IFileScanner>();
                services.AddSingleton<IFileScanner, TestCleanFileScanner>();
            });
        });

        Tenant = await new GoldenTenantSeeder(Factory).SeedAsync();
    }

    public async Task DisposeAsync()
    {
        if (_factory is not null)
        {
            await _factory.DisposeAsync();
        }

        if (_container is not null)
        {
            await _container.DisposeAsync();
        }
    }

    private string ConnectionAs(string user, string password) =>
        new NpgsqlConnectionStringBuilder(AdminConnectionString) { Username = user, Password = password }
            .ConnectionString;

    private async Task ExecuteAsync(string sql)
    {
        await using var connection = new NpgsqlConnection(AdminConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync();
    }

    private async Task MigrateAsync()
    {
        var tenant = new SettableTenantContext();

        // Same order as a deployment: Platform first, then the modules.
        await MigrateAsync(new PlatformDbContext(Options<PlatformDbContext>(PlatformDbContext.Schema), tenant));
        await MigrateAsync(new CoreDbContext(Options<CoreDbContext>(CoreDbContext.Schema), tenant));
        await MigrateAsync(new CostDbContext(Options<CostDbContext>(CostDbContext.Schema), tenant));
        await MigrateAsync(new PlanningDbContext(Options<PlanningDbContext>(PlanningDbContext.Schema), tenant));
        await MigrateAsync(new ProcurementDbContext(Options<ProcurementDbContext>(ProcurementDbContext.Schema), tenant));
        await MigrateAsync(new CashDbContext(Options<CashDbContext>(CashDbContext.Schema), tenant));
        await MigrateAsync(new ReportingDbContext(Options<ReportingDbContext>(ReportingDbContext.Schema), tenant));
        await MigrateAsync(new DocsDbContext(Options<DocsDbContext>(DocsDbContext.Schema), tenant));
    }

    private static async Task MigrateAsync(DbContext context)
    {
        await using (context)
        {
            await context.Database.MigrateAsync();
        }
    }

    private DbContextOptions<TContext> Options<TContext>(string schema)
        where TContext : DbContext =>
        new DbContextOptionsBuilder<TContext>()
            .UseNpgsql(AdminConnectionString, n => n.MigrationsHistoryTable("__ef_migrations_history", schema))
            .UseSnakeCaseNamingConvention()
            .Options;

    private static string RepositoryFile(string relativePath)
    {
        for (var directory = new DirectoryInfo(AppContext.BaseDirectory);
             directory is not null;
             directory = directory.Parent)
        {
            var candidate = Path.Combine(directory.FullName, relativePath);
            if (File.Exists(candidate))
            {
                return candidate;
            }
        }

        throw new FileNotFoundException($"Could not find {relativePath} above the test output folder.");
    }

    private sealed class TestCleanFileScanner : IFileScanner
    {
        public Task<ScanResult> ScanAsync(Stream content, string detectedContentType, CancellationToken cancellationToken = default) =>
            Task.FromResult(new ScanResult(ScanVerdict.Clean, detectedContentType, null));
    }
}

[CollectionDefinition(Name)]
public sealed class GoldenTestGroup : ICollectionFixture<GoldenFixture>
{
    public const string Name = "golden";
}
