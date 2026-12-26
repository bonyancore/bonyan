using Construction.Platform.Infrastructure.Audit;
using Construction.Platform.Infrastructure.Entitlements;
using Construction.Worker;
using Construction.Worker.Observability;

var builder = Host.CreateApplicationBuilder(args);

if (!builder.Environment.IsDevelopment())
{
    builder.Logging.ClearProviders();
    builder.Logging.AddJsonConsole(options =>
    {
        options.IncludeScopes = true;
        options.UseUtcTimestamp = true;
        options.TimestampFormat = "yyyy-MM-ddTHH:mm:ss.fffZ";
    });
}

builder.Services.AddWorkerObservability(builder.Configuration);

var backfillParse = AuditBackfillCli.ParseArgs(args);
if (backfillParse.IsBackfillCommand)
{
    Environment.ExitCode = await AuditBackfillCli.ExecuteAsync(
        args,
        builder.Configuration,
        Console.Out,
        Console.Error);
    return;
}

// Test adapters (in-memory job storage) are refused outside Development/Test.
builder.Services.AddWorkerHostServices(
    builder.Configuration,
    allowInMemoryStores: builder.Environment.IsDevelopment()
        || builder.Environment.IsEnvironment("Test"));

var host = builder.Build();

// BR-CTL-05 / Spec 20 §6: Fail fast on startup if any registered event consumer or job lacks a valid module_code.
EventConsumerModuleCodeValidator.ValidateRegisteredConsumers(builder.Services, host.Services);
EventConsumerModuleCodeValidator.ValidateRegisteredJobs(host.Services);

await host.RunAsync();
