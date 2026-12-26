extern alias WorkerHost;

using System.Diagnostics;
using System.Diagnostics.Metrics;
using System.Net;
using System.Text.Json;
using Construction.Api.Health;
using Construction.Api.Observability;
using Construction.Kernel;
using Construction.Kernel.Tenancy;
using Construction.Messaging;
using Construction.Persistence;
using Construction.Platform.Infrastructure.Jobs.Outbox;
using Construction.Platform.Infrastructure.Observability;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using OpenTelemetry.Metrics;
using OpenTelemetry.Trace;
using Xunit;

namespace Construction.Api.Tests;

public sealed class ObservabilityTests
{
    private const string UnusedConnectionString =
        "Host=127.0.0.1;Port=5432;Database=unused_observability;Username=app;Password=app_dev_pw";

    [Fact]
    public async Task CorrelationId_ValidHeader_IsEchoed()
    {
        using var factory = CreateApiFactory();
        using var client = factory.CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Get, "/health");
        request.Headers.TryAddWithoutValidation(Correlation.HeaderName, "req-123_abc.test");

        using var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(
            "req-123_abc.test",
            response.Headers.GetValues(Correlation.HeaderName).Single());
    }

    [Fact]
    public async Task CorrelationId_MissingHeader_GeneratesGuid()
    {
        using var factory = CreateApiFactory();
        using var client = factory.CreateClient();

        using var response = await client.GetAsync("/health");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var generated = response.Headers.GetValues(Correlation.HeaderName).Single();
        Assert.True(Guid.TryParse(generated, out var parsed));
        Assert.NotEqual(Guid.Empty, parsed);
    }

    [Theory]
    [InlineData("bad correlation id!")]
    [InlineData("contains/slash")]
    [InlineData("")]
    public async Task CorrelationId_MalformedHeader_IsReplaced(string malformed)
    {
        using var factory = CreateApiFactory();
        using var client = factory.CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Get, "/health");
        if (malformed.Length > 0)
        {
            request.Headers.TryAddWithoutValidation(Correlation.HeaderName, malformed);
        }

        using var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var resolved = response.Headers.GetValues(Correlation.HeaderName).Single();
        Assert.NotEqual(malformed, resolved);
        Assert.True(Guid.TryParse(resolved, out _));
    }

    [Fact]
    public async Task CorrelationId_OversizedHeader_IsReplaced()
    {
        using var factory = CreateApiFactory();
        using var client = factory.CreateClient();
        var oversized = new string('a', CorrelationIdMiddleware.MaxLength + 1);
        using var request = new HttpRequestMessage(HttpMethod.Get, "/health");
        request.Headers.TryAddWithoutValidation(Correlation.HeaderName, oversized);

        using var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var resolved = response.Headers.GetValues(Correlation.HeaderName).Single();
        Assert.NotEqual(oversized, resolved);
        Assert.True(Guid.TryParse(resolved, out _));
    }

    [Fact]
    public async Task HealthEndpoint_RemainsUnchanged()
    {
        using var factory = CreateApiFactory();
        using var client = factory.CreateClient();

        using var response = await client.GetAsync("/health");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("ok", await ReadStatusAsync(response));
    }

    [Fact]
    public async Task HealthLive_ReturnsOk()
    {
        using var factory = CreateApiFactory();
        using var client = factory.CreateClient();

        using var response = await client.GetAsync("/health/live");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("ok", await ReadStatusAsync(response));
    }

    [Fact]
    public async Task HealthReady_WhenDatabaseIsHealthy_Returns200()
    {
        using var factory = new HealthFactory(ready: true);
        using var client = factory.CreateClient();

        using var response = await client.GetAsync("/health/ready");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("ready", await ReadStatusAsync(response));
    }

    [Fact]
    public async Task HealthReady_WhenDatabaseIsUnreachable_Returns503WithoutSecrets()
    {
        using var factory = new HealthFactory(ready: false);
        using var client = factory.CreateClient();

        using var response = await client.GetAsync("/health/ready");

        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        var body = await response.Content.ReadAsStringAsync();
        Assert.Equal("not_ready", await ReadStatusAsync(response));
        Assert.DoesNotContain("Password", body, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("Host=", body, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task PostgresReadinessCheck_WithUnreachableDatabase_ReturnsFalseQuickly()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:Default"] =
                    "Host=127.0.0.1;Port=1;Database=postgres;Username=postgres;Password=super-secret-pw;Timeout=1"
            })
            .Build();
        var check = new PostgresDatabaseReadinessCheck(configuration);
        var stopwatch = Stopwatch.StartNew();

        var ready = await check.IsReadyAsync();

        stopwatch.Stop();
        Assert.False(ready);
        Assert.True(stopwatch.Elapsed < TimeSpan.FromSeconds(6), $"Readiness probe took {stopwatch.Elapsed}.");
    }

    [Fact]
    public async Task PostgresReadinessCheck_WithoutConnectionString_ReturnsFalse()
    {
        var configuration = new ConfigurationBuilder().Build();
        var check = new PostgresDatabaseReadinessCheck(configuration);

        Assert.False(await check.IsReadyAsync());
    }

    [Fact]
    public void HostRegistrations_DoNotCrash_WhenOtlpEndpointIsUnset()
    {
        using var apiFactory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Development");
            builder.ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(
                new Dictionary<string, string?>
                {
                    ["ConnectionStrings:Default"] = UnusedConnectionString,
                    ["OTEL_EXPORTER_OTLP_ENDPOINT"] = ""
                }));
        });

        Assert.NotNull(apiFactory.Services.GetRequiredService<TracerProvider>());
        Assert.NotNull(apiFactory.Services.GetRequiredService<MeterProvider>());

        var services = new ServiceCollection();
        services.AddLogging();
        var workerConfig = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["OTEL_EXPORTER_OTLP_ENDPOINT"] = ""
            })
            .Build();
        WorkerHost::Construction.Worker.Observability.ObservabilityRegistration
            .AddWorkerObservability(services, workerConfig);

        using var workerProvider = services.BuildServiceProvider();
        Assert.NotNull(workerProvider.GetRequiredService<TracerProvider>());
        Assert.NotNull(workerProvider.GetRequiredService<MeterProvider>());
    }

    [Fact]
    public async Task OpenTelemetry_TracesAndMetrics_FlowFromApiRequestThroughOutboxToWorkerDispatch()
    {
        var instrumentNames = new List<string>();
        var measurements = new Dictionary<string, double>();
        using var meterListener = new MeterListener();
        meterListener.InstrumentPublished = (instrument, listener) =>
        {
            if (instrument.Meter.Name == "Construction.Platform")
            {
                lock (instrumentNames)
                {
                    instrumentNames.Add(instrument.Name);
                }

                listener.EnableMeasurementEvents(instrument);
            }
        };
        meterListener.SetMeasurementEventCallback<double>((instrument, value, _, _) =>
            measurements[instrument.Name] = value);
        meterListener.SetMeasurementEventCallback<long>((instrument, value, _, _) =>
            measurements[instrument.Name] = value);
        meterListener.Start();

        var dispatchActivities = new List<Activity>();
        using var activityListener = new ActivityListener
        {
            ShouldListenTo = source => source.Name == "Construction.Platform",
            Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllDataAndRecorded,
            SampleUsingParentId = (ref ActivityCreationOptions<string> _) => ActivitySamplingResult.AllDataAndRecorded,
            ActivityStarted = activity =>
            {
                lock (dispatchActivities)
                {
                    dispatchActivities.Add(activity);
                }
            }
        };
        ActivitySource.AddActivityListener(activityListener);

        // 1. Custom metrics are registered and expose the required names and values.
        PlatformTelemetry.RecordOutboxMetrics(new OutboxMetrics(LagSeconds: 12.5, PendingCount: 3, TotalAttempts: 0, DeadCount: 2));
        PlatformTelemetry.RecordJobResult("test.job", "failed", TimeSpan.FromMilliseconds(25));
        meterListener.RecordObservableInstruments();

        Assert.Contains("outbox_lag_seconds", instrumentNames);
        Assert.Contains("outbox_dead_count", instrumentNames);
        Assert.Contains("job_executions_total", instrumentNames);
        Assert.Contains("job_execution_duration_seconds", instrumentNames);
        Assert.Contains("job_failures_total", instrumentNames);
        Assert.Equal(12.5, measurements["outbox_lag_seconds"], 3);
        Assert.Equal(2, measurements["outbox_dead_count"]);
        Assert.Equal(1, measurements["job_executions_total"]);
        Assert.Equal(1, measurements["job_failures_total"]);
        Assert.Equal(0.025, measurements["job_execution_duration_seconds"], 3);

        // 2. API request: middleware propagates the correlation ID to the outbox row.
        var correlationId = Guid.NewGuid();
        var tenantId = Guid.NewGuid();
        var tenantContext = new TestTenantContext(tenantId);
        OutboxMessage? staged = null;

        using (var requestActivity = new Activity("http.request").Start())
        {
            var httpContext = new DefaultHttpContext();
            httpContext.Request.Headers[Correlation.HeaderName] = correlationId.ToString("D");
            var middleware = new CorrelationIdMiddleware(
                async context =>
                {
                    var options = new DbContextOptionsBuilder<TraceOutboxDbContext>()
                        .UseInMemoryDatabase($"observability_trace_{Guid.NewGuid():N}")
                        .Options;
                    await using var db = new TraceOutboxDbContext(options);
                    var writer = new EfOutboxWriter(db, tenantContext);
                    writer.Publish(new TraceFlowEvent(Guid.NewGuid(), "trace-flow"));
                    await db.SaveChangesAsync();
                    staged = await db.Outbox.SingleAsync();
                    Assert.Equal(correlationId.ToString("D"), context.Response.Headers[Correlation.HeaderName].ToString());
                },
                NullLogger<CorrelationIdMiddleware>.Instance);

            await middleware.InvokeAsync(httpContext);

            Assert.Equal(correlationId.ToString("D"), requestActivity.GetTagItem(Correlation.CorrelationIdKey));
            Assert.Equal(correlationId.ToString("D"), requestActivity.GetBaggageItem(Correlation.CorrelationIdKey));
        }

        Assert.NotNull(staged);
        Assert.Equal(correlationId, staged!.CorrelationId);

        // 3. Worker dispatch: the outbox message produces an activity and a delivery with the same correlation ID.
        var repository = new SingleMessageOutboxRepository(staged);
        var delivered = new List<OutboxMessage>();
        var dispatcher = new OutboxDispatcher(
            repository,
            new TestTenantSetter(),
            (message, _) =>
            {
                delivered.Add(message);
                return Task.CompletedTask;
            },
            workerId: "test-worker");

        var processed = await dispatcher.ProcessBatchAsync();

        Assert.Equal(1, processed);
        Assert.Single(delivered);
        var dispatchActivity = dispatchActivities.Single(a => a.OperationName == "outbox.dispatch");
        Assert.Equal(correlationId.ToString("D"), dispatchActivity.GetTagItem(Correlation.CorrelationIdKey));
        Assert.Equal(tenantId.ToString("D"), dispatchActivity.GetTagItem(Correlation.TenantIdKey));
        Assert.Equal(staged.Id.ToString("D"), dispatchActivity.GetTagItem("outbox.message_id"));
        Assert.Equal("platform.trace_flow_test.v1", dispatchActivity.GetTagItem("outbox.event_type"));
    }

    private static WebApplicationFactory<Program> CreateApiFactory() =>
        new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Development");
            builder.ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(
                new Dictionary<string, string?>
                {
                    ["ConnectionStrings:Default"] = UnusedConnectionString
                }));
        });

    private static async Task<string?> ReadStatusAsync(HttpResponseMessage response)
    {
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return document.RootElement.GetProperty("status").GetString();
    }

    private sealed class HealthFactory(bool ready) : WebApplicationFactory<Program>
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment("Development");
            builder.ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(
                new Dictionary<string, string?>
                {
                    ["ConnectionStrings:Default"] = UnusedConnectionString
                }));
            builder.ConfigureTestServices(services =>
            {
                services.RemoveAll<IDatabaseReadinessCheck>();
                services.AddSingleton<IDatabaseReadinessCheck>(new StubReadinessCheck(ready));
            });
        }
    }

    private sealed class StubReadinessCheck(bool ready) : IDatabaseReadinessCheck
    {
        public Task<bool> IsReadyAsync(CancellationToken cancellationToken = default) => Task.FromResult(ready);
    }

    private sealed class TestTenantContext(Guid tenantId) : ITenantContext
    {
        public bool HasTenant => true;
        public TenantId Current => new(tenantId);
    }

    private sealed class TestTenantSetter : ITenantSetter
    {
        public IDisposable BeginScope(TenantId tenantId) => new NoopScope();

        public void SetTenant(TenantId tenantId)
        {
        }

        private sealed class NoopScope : IDisposable
        {
            public void Dispose()
            {
            }
        }
    }

    private sealed class TraceOutboxDbContext(DbContextOptions<TraceOutboxDbContext> options) : DbContext(options)
    {
        public DbSet<OutboxMessage> Outbox => Set<OutboxMessage>();

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            modelBuilder.Entity<OutboxMessage>().HasKey(x => x.Id);
        }
    }

    [EventType("platform.trace_flow_test.v1")]
    private sealed record TraceFlowEvent(Guid AggregateId, string Name);

    private sealed class SingleMessageOutboxRepository(OutboxMessage message) : IOutboxRepository
    {
        private bool _claimed;

        public Task<IReadOnlyList<OutboxMessage>> ClaimBatchAsync(
            int batchSize,
            string workerId,
            TimeSpan leaseDuration,
            CancellationToken cancellationToken = default)
        {
            if (_claimed || message.DispatchedAt is not null)
            {
                return Task.FromResult<IReadOnlyList<OutboxMessage>>([]);
            }

            _claimed = true;
            message.LockedBy = workerId;
            return Task.FromResult<IReadOnlyList<OutboxMessage>>([message]);
        }

        public Task MarkDispatchedAsync(
            Guid messageId,
            DateTimeOffset dispatchedAt,
            CancellationToken cancellationToken = default)
        {
            if (message.Id == messageId)
            {
                message.DispatchedAt = dispatchedAt;
                message.LockedBy = null;
            }

            return Task.CompletedTask;
        }

        public Task MarkFailedAsync(
            OutboxMessage item,
            int attempts,
            DateTimeOffset failedAt,
            DateTimeOffset nextAttemptAt,
            bool isDead,
            string errorClass,
            string lastError,
            string errorCategory,
            CancellationToken cancellationToken = default) => Task.CompletedTask;

        public Task<OutboxMetrics> GetMetricsAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(new OutboxMetrics(0, 0, 0, 0));

        public Task<int> PurgeDispatchedAsync(
            DateTimeOffset olderThan,
            int batchSize,
            CancellationToken cancellationToken = default) => Task.FromResult(0);
    }
}
