using Construction.Messaging;
using Construction.Platform.Core.Domain.Entitlements;
using Construction.Platform.Infrastructure.Jobs.Runner;
using Microsoft.Extensions.DependencyInjection;

namespace Construction.Platform.Infrastructure.Entitlements;

/// <summary>
/// Startup/build validator enforcing Spec 17 §6 BR-CTL-05 and Spec 20 §5 &amp; §6:
/// every registered event consumer (<see cref="IEventConsumer"/> / <see cref="IEventHandler{TEvent}"/>)
/// and background job (<see cref="IJob"/>) must declare a non-blank <c>ModuleCode</c>
/// that exists in <see cref="Release1ModuleCatalog"/>.
/// </summary>
public static class EventConsumerModuleCodeValidator
{
    public static IReadOnlyList<(Type ConsumerType, string ModuleCode)> ValidateRegisteredConsumers(
        IServiceCollection services,
        IServiceProvider serviceProvider)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(serviceProvider);

        var consumerServiceTypes = services
            .Where(d => typeof(IEventConsumer).IsAssignableFrom(d.ServiceType)
                        || (d.ImplementationType is not null && typeof(IEventConsumer).IsAssignableFrom(d.ImplementationType)))
            .Select(d => d.ServiceType)
            .Distinct()
            .ToList();

        var discovered = new List<(Type ConsumerType, string ModuleCode)>();
        var violations = new List<string>();
        var seenInstances = new HashSet<Type>();

        using var scope = serviceProvider.CreateScope();
        foreach (var serviceType in consumerServiceTypes)
        {
            foreach (var instance in scope.ServiceProvider.GetServices(serviceType))
            {
                if (instance is not IEventConsumer consumer)
                {
                    continue;
                }

                var concreteType = consumer.GetType();
                if (!seenInstances.Add(concreteType))
                {
                    continue;
                }

                var code = consumer.ModuleCode;
                if (string.IsNullOrWhiteSpace(code))
                {
                    violations.Add($"{concreteType.FullName}: ModuleCode is null, empty, or whitespace.");
                    continue;
                }

                if (Release1ModuleCatalog.FindModule(code) is null)
                {
                    violations.Add($"{concreteType.FullName}: ModuleCode '{code}' does not exist in Release1ModuleCatalog.");
                    continue;
                }

                discovered.Add((concreteType, code.Trim().ToLowerInvariant()));
            }
        }

        if (violations.Count > 0)
        {
            throw new InvalidOperationException(
                $"BR-CTL-05 event consumer ModuleCode validation failed:{Environment.NewLine}{string.Join(Environment.NewLine, violations)}");
        }

        return discovered;
    }

    public static IReadOnlyList<(Type JobType, string ModuleCode)> ValidateRegisteredJobs(
        IServiceProvider serviceProvider)
    {
        ArgumentNullException.ThrowIfNull(serviceProvider);

        var discovered = new List<(Type JobType, string ModuleCode)>();
        var violations = new List<string>();

        foreach (var job in serviceProvider.GetServices<IJob>())
        {
            var concreteType = job.GetType();
            var code = job.ModuleCode;
            if (string.IsNullOrWhiteSpace(code))
            {
                violations.Add($"{concreteType.FullName}: ModuleCode is null, empty, or whitespace.");
                continue;
            }

            if (Release1ModuleCatalog.FindModule(code) is null)
            {
                violations.Add($"{concreteType.FullName}: ModuleCode '{code}' does not exist in Release1ModuleCatalog.");
                continue;
            }

            discovered.Add((concreteType, code.Trim().ToLowerInvariant()));
        }

        if (violations.Count > 0)
        {
            throw new InvalidOperationException(
                $"BR-CTL-05 job ModuleCode validation failed:{Environment.NewLine}{string.Join(Environment.NewLine, violations)}");
        }

        return discovered;
    }
}
