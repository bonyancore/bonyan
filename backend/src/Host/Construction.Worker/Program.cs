using Construction.Kernel.Tenancy;
using Construction.Platform.Infrastructure.Audit;
using Construction.Platform.Infrastructure.Entitlements;
using Construction.Worker;
using Microsoft.AspNetCore.Routing;

var builder = Host.CreateApplicationBuilder(args);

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

// Routing services are required by AddAuthorization (registered by PlatformModule)
// even though the worker has no HTTP endpoints.
builder.Services.AddRouting();

// Ambient tenant is set per job by JobRunner; default fails closed.
builder.Services.AddSingleton<AsyncLocalTenantContext>();
builder.Services.AddSingleton<ITenantContext>(sp => sp.GetRequiredService<AsyncLocalTenantContext>());
builder.Services.AddSingleton<ITenantSetter>(sp => sp.GetRequiredService<AsyncLocalTenantContext>());

// Test adapters (in-memory job storage) are refused outside Development/Test.
builder.Services.AddAppModules(
    builder.Configuration,
    allowInMemoryStores: builder.Environment.IsDevelopment()
        || builder.Environment.IsEnvironment("Test"));

var host = builder.Build();

// BR-CTL-05 / Spec 20 §6: Fail fast on startup if any registered event consumer or job lacks a valid module_code.
EventConsumerModuleCodeValidator.ValidateRegisteredConsumers(builder.Services, host.Services);
EventConsumerModuleCodeValidator.ValidateRegisteredJobs(host.Services);

await host.RunAsync();
