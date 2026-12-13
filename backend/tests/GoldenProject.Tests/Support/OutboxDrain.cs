using Construction.Kernel.Tenancy;
using Construction.Platform.Infrastructure.Jobs.Outbox;
using Microsoft.Extensions.DependencyInjection;

namespace Construction.GoldenProject.Tests.Support;

/// <summary>Runs the real dispatcher until nothing is left to claim, so no test has to sleep.</summary>
public static class OutboxDrain
{
    private const int MaxRounds = 50;

    public static async Task RunAsync(IServiceProvider provider, CancellationToken ct = default)
    {
        var dispatcher = new OutboxDispatcher(
            provider.GetRequiredService<IOutboxRepository>(),
            provider.GetRequiredService<ITenantSetter>(),
            provider.GetRequiredService<IOutboxConsumerRegistry>().DeliverAsync,
            "golden-tests");

        for (var round = 0; round < MaxRounds; round++)
        {
            if (await dispatcher.ProcessBatchAsync(batchSize: 200, cancellationToken: ct) == 0)
            {
                return;
            }
        }

        throw new InvalidOperationException("The outbox did not drain.");
    }
}
