extern alias WorkerHost;

using System.Reflection;
using Construction.Messaging;
using Construction.Persistence;
using Construction.Platform.Infrastructure;
using Construction.Platform.Infrastructure.Jobs.Outbox;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Construction.Architecture.Tests;

/// <summary>
/// PLT-215 / PLT-234: Ensures every integration event declared across module Contracts assemblies
/// (and Platform infrastructure) is registered for outbox deserialization and wired in the Worker host.
/// </summary>
public sealed class OutboxEventRegistryCompletenessTests
{
    private sealed class RecordingRegistrar : IOutboxConsumerRegistry
    {
        public Dictionary<string, Type> Mappings { get; } = new(StringComparer.OrdinalIgnoreCase);

        public void RegisterEventType(string eventType, Type payloadType)
        {
            Mappings[eventType] = payloadType;
        }

        public Task DeliverAsync(OutboxMessage message, CancellationToken cancellationToken = default) =>
            Task.CompletedTask;
    }

    [Fact]
    public void AllContractAndPlatformIntegrationEvents_AreRegisteredWithOutboxRegistry()
    {
        var registrar = new RecordingRegistrar();
        PlatformInfrastructureRegistration.RegisterPlatformOutboxEvents(registrar);

        var registrationTypes = FindAllRegistrationTypes();
        Assert.NotEmpty(registrationTypes);

        foreach (var type in registrationTypes)
        {
            var instance = (IOutboxEventTypeRegistration)Activator.CreateInstance(type, nonPublic: true)!;
            instance.RegisterEventTypes(registrar);
        }

        var missing = new List<string>();

        var contractsAssemblies = SolutionInventory.SrcProjects
            .Where(p => p.Role == ProjectRole.ModuleContracts)
            .Select(SolutionInventory.LoadAssembly)
            .ToList();

        var platformInfraAssembly = SolutionInventory.LoadAssembly(
            SolutionInventory.SrcProjects.Single(p => string.Equals(p.Name, "Platform.Infrastructure", StringComparison.OrdinalIgnoreCase)));

        var assembliesToScan = contractsAssemblies.Append(platformInfraAssembly);

        foreach (var assembly in assembliesToScan)
        {
            var eventTypes = assembly.GetTypes()
                .Where(t => t is { IsAbstract: false, IsInterface: false })
                .Where(t =>
                    t.GetCustomAttribute<EventTypeAttribute>(inherit: false) is not null
                    || typeof(IIntegrationEvent).IsAssignableFrom(t));

            foreach (var eventType in eventTypes)
            {
                if (!EventTypeAttribute.TryGetEventType(eventType, out var eventName) || string.IsNullOrWhiteSpace(eventName))
                {
                    missing.Add($"{eventType.FullName} implements IIntegrationEvent without [EventType] attribute.");
                    continue;
                }

                if (!registrar.Mappings.ContainsKey(eventName))
                {
                    missing.Add($"{eventName} ({eventType.FullName})");
                }
            }
        }

        Assert.True(
            missing.Count == 0,
            "Unregistered outbox integration event type(s) found:" + Environment.NewLine
            + string.Join(Environment.NewLine, missing.Order(StringComparer.Ordinal)));
    }

    [Fact]
    public void WorkerHost_RegistersEveryOutboxEventTypeRegistrationInDi()
    {
        var expectedRegistrationTypes = FindAllRegistrationTypes()
            .ToHashSet();
        Assert.NotEmpty(expectedRegistrationTypes);

        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:Default"] = "Host=127.0.0.1;Database=unused;Username=unused;Password=unused",
                ["Modules:Platform"] = "true",
                ["Modules:Cost"] = "true",
                ["Modules:Cash"] = "true",
                ["Modules:Reporting"] = "true"
            })
            .Build();

        var services = new ServiceCollection();
        var appModulesType = typeof(WorkerHost::Program).Assembly.GetType("Construction.Worker.AppModules", throwOnError: true)!;
        var addWorkerHostServices = appModulesType.GetMethod(
            "AddWorkerHostServices",
            BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic)!;

        addWorkerHostServices.Invoke(null, [services, config, true]);

        var registeredTypes = services
            .Where(d => d.ServiceType == typeof(IOutboxEventTypeRegistration))
            .Select(d => d.ImplementationType ?? d.ImplementationInstance?.GetType())
            .Where(t => t is not null)
            .Cast<Type>()
            .ToHashSet();

        var missing = expectedRegistrationTypes
            .Except(registeredTypes)
            .Select(t => t.FullName!)
            .Order(StringComparer.Ordinal)
            .ToList();

        Assert.True(
            missing.Count == 0,
            "Worker DI graph is missing IOutboxEventTypeRegistration implementation(s):" + Environment.NewLine
            + string.Join(Environment.NewLine, missing));
    }

    private static List<Type> FindAllRegistrationTypes()
    {
        var result = new List<Type>();

        foreach (var project in SolutionInventory.SrcProjects.Where(p => p.Role == ProjectRole.ModuleInfrastructure))
        {
            var assembly = SolutionInventory.LoadAssembly(project);
            result.AddRange(assembly.GetTypes()
                .Where(t => t is { IsAbstract: false, IsInterface: false }
                    && typeof(IOutboxEventTypeRegistration).IsAssignableFrom(t)));
        }

        return result;
    }
}
