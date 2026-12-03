using System.Reflection;
using Construction.Modules;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Construction.Architecture.Tests;

public sealed class ArchitectureRulesTests
{
    private static readonly string[] ModuleNames = ["Platform", "Core", "Procurement"];
    private static readonly string[] ModuleLayerSuffixes = [".Contracts", ".Core", ".Infrastructure", ".Api", ".Module"];

    private static List<Assembly> LoadSolutionAssemblies()
    {
        var baseDir = AppContext.BaseDirectory;
        var assemblies = new List<Assembly>();

        foreach (var dll in Directory.EnumerateFiles(baseDir, "Construction.*.dll"))
        {
            var name = Path.GetFileNameWithoutExtension(dll);
            if (name.EndsWith(".Tests", StringComparison.Ordinal))
            {
                continue;
            }

            assemblies.Add(Assembly.LoadFrom(dll));
        }

        return assemblies;
    }

    private static string? GetModuleName(string? assemblyName)
    {
        if (string.IsNullOrEmpty(assemblyName))
        {
            return null;
        }

        foreach (var module in ModuleNames)
        {
            if (assemblyName.StartsWith($"Construction.{module}.", StringComparison.Ordinal) ||
                assemblyName.StartsWith($"{module}.", StringComparison.Ordinal))
            {
                return module;
            }
        }

        return null;
    }

    [Fact]
    public void Core_assemblies_do_not_reference_ef_core_or_aspnetcore()
    {
        var coreAssemblies = LoadSolutionAssemblies()
            .Where(a => a.GetName().Name?.EndsWith(".Core", StringComparison.Ordinal) == true)
            .ToList();

        Assert.NotEmpty(coreAssemblies);

        foreach (var assembly in coreAssemblies)
        {
            var forbidden = assembly.GetReferencedAssemblies()
                .Select(r => r.Name!)
                .Where(name => name.StartsWith("Microsoft.EntityFrameworkCore", StringComparison.Ordinal) ||
                               name.StartsWith("Microsoft.AspNetCore", StringComparison.Ordinal))
                .ToList();

            Assert.True(
                forbidden.Count == 0,
                $"{assembly.GetName().Name} must not reference EF Core or ASP.NET Core, but references: {string.Join(", ", forbidden)}");
        }
    }

    [Fact]
    public void Modules_reference_other_modules_only_through_contracts()
    {
        var assemblies = LoadSolutionAssemblies();

        foreach (var assembly in assemblies)
        {
            var ownerModule = GetModuleName(assembly.GetName().Name);
            if (ownerModule is null)
            {
                continue;
            }

            foreach (var reference in assembly.GetReferencedAssemblies())
            {
                var targetModule = GetModuleName(reference.Name);
                if (targetModule is null || string.Equals(ownerModule, targetModule, StringComparison.Ordinal))
                {
                    continue;
                }

                Assert.True(
                    reference.Name!.EndsWith(".Contracts", StringComparison.Ordinal),
                    $"{assembly.GetName().Name} (module {ownerModule}) may only reference {targetModule}.Contracts, not {reference.Name}");
            }
        }
    }

    [Fact]
    public void Shared_assemblies_do_not_reference_any_module_assembly()
    {
        var sharedPrefixes = new[]
        {
            "Construction.Kernel",
            "Construction.Messaging",
            "Construction.Modules",
            "Construction.Persistence",
            "Construction.Web"
        };

        var sharedAssemblies = LoadSolutionAssemblies()
            .Where(a => sharedPrefixes.Contains(a.GetName().Name, StringComparer.Ordinal))
            .ToList();

        Assert.Equal(sharedPrefixes.Length, sharedAssemblies.Count);

        foreach (var assembly in sharedAssemblies)
        {
            var moduleRefs = assembly.GetReferencedAssemblies()
                .Select(r => r.Name!)
                .Where(name => GetModuleName(name) is not null &&
                               ModuleLayerSuffixes.Any(s => name.EndsWith(s, StringComparison.Ordinal)))
                .ToList();

            Assert.True(
                moduleRefs.Count == 0,
                $"{assembly.GetName().Name} must not reference module assemblies: {string.Join(", ", moduleRefs)}");
        }
    }

    [Fact]
    public void All_IModule_implementations_have_unique_non_empty_codes()
    {
        var moduleTypes = LoadSolutionAssemblies()
            .SelectMany(a => a.GetTypes())
            .Where(t => typeof(IModule).IsAssignableFrom(t) && t is { IsInterface: false, IsAbstract: false })
            .ToList();

        Assert.NotEmpty(moduleTypes);

        var codes = new HashSet<string>(StringComparer.Ordinal);
        foreach (var type in moduleTypes)
        {
            var instance = (IModule)Activator.CreateInstance(type)!;
            Assert.False(string.IsNullOrWhiteSpace(instance.Code), $"{type.FullName}.Code must not be empty");
            Assert.True(codes.Add(instance.Code), $"Duplicate IModule.Code '{instance.Code}' on {type.FullName}");
        }
    }

    [Fact]
    public void ErrorCodes_constants_start_with_module_prefix_and_contain_no_uppercase()
    {
        var errorCodeTypes = LoadSolutionAssemblies()
            .SelectMany(a => a.GetTypes())
            .Where(t => t.Name.EndsWith("ErrorCodes", StringComparison.Ordinal))
            .ToList();

        Assert.NotEmpty(errorCodeTypes);

        foreach (var type in errorCodeTypes)
        {
            var moduleName = GetModuleName(type.Assembly.GetName().Name);
            if (moduleName is null)
            {
                continue;
            }

            var expectedPrefix = moduleName.ToLowerInvariant() + ".";
            var fields = type.GetFields(BindingFlags.Public | BindingFlags.Static | BindingFlags.FlattenHierarchy)
                .Where(f => f.IsLiteral && !f.IsInitOnly && f.FieldType == typeof(string));

            foreach (var field in fields)
            {
                var value = (string)field.GetRawConstantValue()!;
                Assert.True(
                    value.StartsWith(expectedPrefix, StringComparison.Ordinal),
                    $"{type.Name}.{field.Name} = '{value}' must start with '{expectedPrefix}'");
                Assert.True(
                    value.Equals(value.ToLowerInvariant(), StringComparison.Ordinal),
                    $"{type.Name}.{field.Name} = '{value}' must not contain uppercase characters");
            }
        }
    }

    [Fact]
    public void Every_module_endpoint_carries_ModuleCodeEndpointMetadata()
    {
        using var factory = new WebApplicationFactory<Program>();
        var dataSource = factory.Services.GetRequiredService<EndpointDataSource>();

        var endpoints = dataSource.Endpoints
            .OfType<RouteEndpoint>()
            .Where(e => e.RoutePattern.RawText?.StartsWith("/api/v1/", StringComparison.Ordinal) == true)
            .ToList();

        Assert.NotEmpty(endpoints);

        var missing = endpoints
            .Where(e => e.Metadata.GetMetadata<ModuleCodeEndpointMetadata>() is null)
            .Select(e => e.DisplayName ?? e.RoutePattern.RawText ?? "(unnamed)")
            .ToList();

        Assert.True(
            missing.Count == 0,
            $"Module endpoints missing ModuleCodeEndpointMetadata: {string.Join(", ", missing)}");
    }
}
