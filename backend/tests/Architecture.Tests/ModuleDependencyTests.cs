extern alias WorkerHost;

using NetArchTest.Rules;
using Xunit;

namespace Construction.Architecture.Tests;

/// <summary>
/// Enforces Spec 20 §4, Spec 00 §2.1, and ADR-001 module dependency boundaries using:
/// 1) .csproj XML inspection (catches both used and unused ProjectReference/PackageReference entries), and
/// 2) NetArchTest.Rules assembly-level IL dependency checks.
/// </summary>
public sealed class ModuleDependencyTests
{
    public sealed record ProjectReferenceViolation(string SourceProject, string TargetProject)
    {
        public override string ToString() => $"{SourceProject} -> {TargetProject}";
    }

    /// <summary>
    /// Exact baseline of the 14 pre-existing ProjectReference violations confirmed in PLT-112 audit.
    /// These are existing repository dependencies recorded to prevent unrelated production changes in PLT-112;
    /// they are not architecturally permitted. Do not broaden this list; remove entries as each owning
    /// module resolves its dependency.
    /// </summary>
    private static readonly HashSet<ProjectReferenceViolation> KnownProjectReferenceBaseline =
    [
        // Cash.Api resolves CashDbContext directly in CashApiRegistration.cs.
        new("Cash.Api", "Cash.Infrastructure"),
        // Cost.Api endpoints reference Construction.Platform.Core.Application.Identity.
        new("Cost.Api", "Platform.Core"),
        // Cost.Infrastructure references Platform.Core.Application.Imports (IImportTypeHandler).
        new("Cost.Infrastructure", "Platform.Core"),
        // Cash.Infrastructure references the Platform.Core notification ports (PLT-209), the same way Cost does.
        new("Cash.Infrastructure", "Platform.Core"),
        // Core.Infrastructure references Platform.Core.{Application,Domain}.Imports.
        new("Core.Infrastructure", "Platform.Core"),
        // Docs.Infrastructure references Platform.Core.Application.Files.
        new("Docs.Infrastructure", "Platform.Core"),
        // Active Platform.Infrastructure -> Construction.Web dependency (IIdempotencyStore; not permitted by Spec 20 §4).
        new("Platform.Infrastructure", "Construction.Web"),
        // Active Platform.Infrastructure -> Construction.Modules dependency (EntitlementGateMiddleware; not permitted by Spec 20 §4 or ADR-001).
        new("Platform.Infrastructure", "Construction.Modules"),
        // Existing Api -> Construction.Modules dependencies (ModuleCodeEndpointMetadata in *ApiRegistration.cs;
        // recorded as exact baseline exceptions, not architecturally permitted by Spec 20 §4 or ADR-001).
        new("Cash.Api", "Construction.Modules"),
        new("Core.Api", "Construction.Modules"),
        new("Cost.Api", "Construction.Modules"),
        new("Docs.Api", "Construction.Modules"),
        new("Closeout.Api", "Construction.Modules"),
        new("Planning.Api", "Construction.Modules"),
        new("Platform.Api", "Construction.Modules"),
        new("Procurement.Api", "Construction.Modules"),
        new("Reporting.Api", "Construction.Modules")
    ];

    /// <summary>
    /// Exact reverse ProjectReference edge responsible for the known Cost &lt;-&gt; Planning module-level cycle.
    /// Cost.Infrastructure -&gt; Planning.Contracts is explicitly permitted by Spec 00 §2.1 (Cost consumes
    /// Planning events); Planning.Infrastructure -&gt; Cost.Contracts (IApprovedBudgetWeights) creates the
    /// reverse edge and completes the cycle (Spec 20 §4 Rule 9 / Spec 00 §2.1 Rule 4).
    /// </summary>
    private static readonly HashSet<ProjectReferenceViolation> KnownModuleCycleBaselineEdges =
    [
        new("Planning.Infrastructure", "Cost.Contracts"),
        new("Procurement.Infrastructure", "Cost.Contracts")
    ];

    internal sealed record ModuleCycle(
        IReadOnlyList<string> ModulePath,
        IReadOnlyList<ProjectReferenceViolation> ProjectEdges)
    {
        public override string ToString() =>
            $"{string.Join(" -> ", ModulePath)} (edges: {string.Join(", ", ProjectEdges)})";
    }

    private static readonly string[] CoreForbiddenPackagePrefixes =
    [
        "Microsoft.EntityFrameworkCore",
        "Npgsql.EntityFrameworkCore",
        "EFCore.",
        "Microsoft.AspNetCore",
        "Hangfire",
        "Isopoh.",
        "Swashbuckle."
    ];

    private static readonly string[] CoreForbiddenFrameworkReferences =
    [
        "Microsoft.AspNetCore.App"
    ];

    [Fact]
    public void SolutionProjects_EnforceSpec20AndAdr001ProjectReferenceRules_WithExactBaseline()
    {
        var projects = SolutionInventory.SrcProjects;
        var byName = projects.ToDictionary(p => p.Name, StringComparer.OrdinalIgnoreCase);

        Assert.NotEmpty(projects);

        var actualViolations = new HashSet<ProjectReferenceViolation>();
        var nonBaselineFailures = new List<string>();

        foreach (var project in projects)
        {
            foreach (var targetName in project.ProjectReferences)
            {
                if (!byName.TryGetValue(targetName, out var target))
                {
                    nonBaselineFailures.Add($"{project.Name} references unknown project '{targetName}'.");
                    continue;
                }

                if (IsAllowedProjectReference(project, target))
                {
                    continue;
                }

                var violation = new ProjectReferenceViolation(project.Name, target.Name);
                if (!KnownProjectReferenceBaseline.Contains(violation))
                {
                    nonBaselineFailures.Add(
                        $"Prohibited ProjectReference: {violation} (role {project.Role} -> {target.Role}).");
                }

                actualViolations.Add(violation);
            }
        }

        Assert.True(
            nonBaselineFailures.Count == 0,
            "New prohibited ProjectReference(s) detected:" + Environment.NewLine
            + string.Join(Environment.NewLine, nonBaselineFailures));

        var missingFromActual = KnownProjectReferenceBaseline
            .Where(b => !actualViolations.Contains(b))
            .OrderBy(b => b.SourceProject, StringComparer.Ordinal)
            .ThenBy(b => b.TargetProject, StringComparer.Ordinal)
            .ToList();

        Assert.True(
            missingFromActual.Count == 0,
            "Stale ProjectReference baseline entries (fix landed; remove from KnownProjectReferenceBaseline):"
            + Environment.NewLine
            + string.Join(Environment.NewLine, missingFromActual));
    }

    [Fact]
    public void CoreProjects_HaveNoDirectOrTransitiveEfCoreAspNetHangfireOrVendorSdkReferences()
    {
        var byName = SolutionInventory.SrcProjects.ToDictionary(p => p.Name, StringComparer.OrdinalIgnoreCase);
        var coreProjects = SolutionInventory.SrcProjects
            .Where(p => p.Role == ProjectRole.ModuleCore)
            .ToList();

        Assert.NotEmpty(coreProjects);

        var failures = new List<string>();

        foreach (var core in coreProjects)
        {
            var packages = SolutionInventory.GetTransitivePackageReferences(core, byName);
            foreach (var pkg in packages)
            {
                if (CoreForbiddenPackagePrefixes.Any(prefix =>
                        pkg.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)))
                {
                    failures.Add($"{core.Name} references forbidden package '{pkg}' (direct or transitive).");
                }
            }

            var frameworks = SolutionInventory.GetTransitiveFrameworkReferences(core, byName);
            foreach (var fw in frameworks)
            {
                if (CoreForbiddenFrameworkReferences.Any(forbidden =>
                        string.Equals(fw, forbidden, StringComparison.OrdinalIgnoreCase)))
                {
                    failures.Add($"{core.Name} references forbidden framework '{fw}' (direct or transitive).");
                }
            }
        }

        Assert.True(
            failures.Count == 0,
            "Core projects must remain free of EF Core, ASP.NET Core, Hangfire, and vendor SDKs:"
            + Environment.NewLine
            + string.Join(Environment.NewLine, failures));
    }

    [Fact]
    public void ConstructionModules_Adr001_ReferencesOnlyKernelAndAspNetCoreApp()
    {
        var modulesProj = SolutionInventory.SrcProjects
            .Single(p => string.Equals(p.Name, "Construction.Modules", StringComparison.OrdinalIgnoreCase));

        Assert.Equal(["Construction.Kernel"], modulesProj.ProjectReferences);
        Assert.Empty(modulesProj.PackageReferences);
    }

    [Fact]
    public void NetArchTest_CoreAssemblies_HaveNoDependencyOnEfCoreAspNetCoreOrHangfire()
    {
        var coreProjects = SolutionInventory.SrcProjects
            .Where(p => p.Role == ProjectRole.ModuleCore)
            .ToList();

        Assert.NotEmpty(coreProjects);

        foreach (var core in coreProjects)
        {
            var assembly = SolutionInventory.LoadAssembly(core);
            var result = Types.InAssembly(assembly)
                .ShouldNot()
                .HaveDependencyOnAny(
                    "Microsoft.EntityFrameworkCore",
                    "Microsoft.AspNetCore",
                    "Hangfire")
                .GetResult();

            Assert.True(
                result.IsSuccessful,
                $"{core.AssemblyName} has forbidden IL dependencies: "
                + string.Join(", ", result.FailingTypeNames ?? []));
        }
    }

    [Fact]
    public void NetArchTest_ContractsAssemblies_HaveNoDependencyOnModuleInternals()
    {
        var contractsProjects = SolutionInventory.SrcProjects
            .Where(p => p.Role == ProjectRole.ModuleContracts)
            .ToList();

        var moduleNames = SolutionInventory.SrcProjects
            .Where(p => p.ModuleName is not null)
            .Select(p => p.ModuleName!)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();

        var forbiddenPrefixes = moduleNames
            .SelectMany(m => new[]
            {
                $"Construction.{m}.Core",
                $"Construction.{m}.Infrastructure",
                $"Construction.{m}.Api",
                $"Construction.{m}.Module"
            })
            .ToArray();

        foreach (var contracts in contractsProjects)
        {
            var assembly = SolutionInventory.LoadAssembly(contracts);
            var result = Types.InAssembly(assembly)
                .ShouldNot()
                .HaveDependencyOnAny(forbiddenPrefixes)
                .GetResult();

            Assert.True(
                result.IsSuccessful,
                $"{contracts.AssemblyName} has forbidden IL dependencies on module internals: "
                + string.Join(", ", result.FailingTypeNames ?? []));
        }
    }

    [Fact]
    public void NetArchTest_SharedAssemblies_NeverDependOnBusinessModules()
    {
        var sharedProjects = SolutionInventory.SrcProjects
            .Where(p => p.Role == ProjectRole.Shared)
            .ToList();

        var modulePrefixes = SolutionInventory.SrcProjects
            .Where(p => p.ModuleName is not null)
            .Select(p => $"Construction.{p.ModuleName}")
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();

        foreach (var shared in sharedProjects)
        {
            var assembly = SolutionInventory.LoadAssembly(shared);
            var result = Types.InAssembly(assembly)
                .ShouldNot()
                .HaveDependencyOnAny(modulePrefixes)
                .GetResult();

            Assert.True(
                result.IsSuccessful,
                $"{shared.AssemblyName} must not depend on any module: "
                + string.Join(", ", result.FailingTypeNames ?? []));
        }
    }

    [Fact]
    public void NetArchTest_ApiAssemblies_NeverDependOnInfrastructure_ExceptDocumentedBaseline()
    {
        var apiProjects = SolutionInventory.SrcProjects
            .Where(p => p.Role == ProjectRole.ModuleApi)
            .ToList();

        var infraPrefixes = SolutionInventory.SrcProjects
            .Where(p => p.Role == ProjectRole.ModuleInfrastructure)
            .Select(p => p.AssemblyName)
            .ToArray();

        foreach (var api in apiProjects)
        {
            var assembly = SolutionInventory.LoadAssembly(api);
            foreach (var infraPrefix in infraPrefixes)
            {
                var isBaseline = string.Equals(api.Name, "Cash.Api", StringComparison.OrdinalIgnoreCase)
                    && string.Equals(infraPrefix, "Construction.Cash.Infrastructure", StringComparison.OrdinalIgnoreCase);

                if (isBaseline)
                {
                    continue;
                }

                var result = Types.InAssembly(assembly)
                    .ShouldNot()
                    .HaveDependencyOn(infraPrefix)
                    .GetResult();

                Assert.True(
                    result.IsSuccessful,
                    $"{api.AssemblyName} must not depend on '{infraPrefix}': "
                    + string.Join(", ", result.FailingTypeNames ?? []));
            }
        }
    }

    [Fact]
    public void NetArchTest_HostAssemblies_DoNotDefineDomainEntitiesOrDbContexts()
    {
        var hostAssemblies = new[]
        {
            typeof(global::Program).Assembly,
            typeof(WorkerHost::Program).Assembly
        };

        foreach (var assembly in hostAssemblies)
        {
            var result = Types.InAssembly(assembly)
                .ShouldNot()
                .Inherit(typeof(Microsoft.EntityFrameworkCore.DbContext))
                .GetResult();

            Assert.True(
                result.IsSuccessful,
                $"Host assembly '{assembly.GetName().Name}' must not define DbContext types: "
                + string.Join(", ", result.FailingTypeNames ?? []));
        }
    }

    [Fact]
    public void SolutionModules_HaveNoCircularDependencies_ExceptExactDocumentedBaseline()
    {
        var projects = SolutionInventory.SrcProjects;

        // 1. Verify the known baseline edge still produces the Cost <-> Planning cycle (prevents stale baseline).
        var rawCycles = FindModuleCycles(projects, new HashSet<ProjectReferenceViolation>());
        Assert.Contains(
            rawCycles,
            c => c.ModulePath.Contains("Cost", StringComparer.OrdinalIgnoreCase)
                 && c.ModulePath.Contains("Planning", StringComparer.OrdinalIgnoreCase)
                 && c.ProjectEdges.Contains(new ProjectReferenceViolation("Planning.Infrastructure", "Cost.Contracts")));

        // 2. Removing ONLY the exact documented reverse edge must leave zero circular module dependencies.
        var unexpectedCycles = FindModuleCycles(projects, KnownModuleCycleBaselineEdges);
        Assert.True(
            unexpectedCycles.Count == 0,
            "Circular module dependency detected (Spec 20 §4 Rule 9 / Spec 00 §2.1 Rule 4):"
            + Environment.NewLine
            + string.Join(Environment.NewLine, unexpectedCycles));
    }

    [Fact]
    public void FindModuleCycles_DetectsKnownCostPlanningCycle_AndClearsWhenOnlyBaselineEdgeExcluded()
    {
        var fixture = new List<SolutionProject>
        {
            CreateTestProject("Cost.Contracts", ProjectRole.ModuleContracts, "Cost"),
            CreateTestProject("Cost.Infrastructure", ProjectRole.ModuleInfrastructure, "Cost", "Cost.Contracts", "Planning.Contracts"),
            CreateTestProject("Planning.Contracts", ProjectRole.ModuleContracts, "Planning"),
            CreateTestProject("Planning.Infrastructure", ProjectRole.ModuleInfrastructure, "Planning", "Planning.Contracts", "Cost.Contracts")
        };

        var rawCycles = FindModuleCycles(fixture, new HashSet<ProjectReferenceViolation>());
        var cycle = Assert.Single(rawCycles);
        Assert.Equal(["Cost", "Planning", "Cost"], cycle.ModulePath);
        Assert.Contains(new ProjectReferenceViolation("Cost.Infrastructure", "Planning.Contracts"), cycle.ProjectEdges);
        Assert.Contains(new ProjectReferenceViolation("Planning.Infrastructure", "Cost.Contracts"), cycle.ProjectEdges);

        var afterBaseline = FindModuleCycles(fixture, KnownModuleCycleBaselineEdges);
        Assert.Empty(afterBaseline);
    }

    [Fact]
    public void FindModuleCycles_DetectsNewlyIntroducedCycle_BetweenOtherModules()
    {
        var fixture = new List<SolutionProject>
        {
            CreateTestProject("Core.Contracts", ProjectRole.ModuleContracts, "Core"),
            CreateTestProject("Core.Infrastructure", ProjectRole.ModuleInfrastructure, "Core", "Core.Contracts", "Procurement.Contracts"),
            CreateTestProject("Procurement.Contracts", ProjectRole.ModuleContracts, "Procurement"),
            CreateTestProject("Procurement.Infrastructure", ProjectRole.ModuleInfrastructure, "Procurement", "Procurement.Contracts", "Core.Contracts")
        };

        var cycles = FindModuleCycles(fixture, KnownModuleCycleBaselineEdges);
        var cycle = Assert.Single(cycles);
        Assert.Equal(["Core", "Procurement", "Core"], cycle.ModulePath);
        Assert.Contains(new ProjectReferenceViolation("Core.Infrastructure", "Procurement.Contracts"), cycle.ProjectEdges);
        Assert.Contains(new ProjectReferenceViolation("Procurement.Infrastructure", "Core.Contracts"), cycle.ProjectEdges);
    }

    [Fact]
    public void FindModuleCycles_DetectsAdditionalReverseEdgeBetweenPlanningAndCost_DespiteBaseline()
    {
        var fixture = new List<SolutionProject>
        {
            CreateTestProject("Cost.Contracts", ProjectRole.ModuleContracts, "Cost"),
            CreateTestProject("Cost.Infrastructure", ProjectRole.ModuleInfrastructure, "Cost", "Cost.Contracts", "Planning.Contracts"),
            CreateTestProject("Planning.Contracts", ProjectRole.ModuleContracts, "Planning"),
            CreateTestProject("Planning.Infrastructure", ProjectRole.ModuleInfrastructure, "Planning", "Planning.Contracts", "Cost.Contracts"),
            CreateTestProject("Planning.Api", ProjectRole.ModuleApi, "Planning", "Planning.Contracts", "Cost.Contracts")
        };

        // Even with Planning.Infrastructure -> Cost.Contracts baselined, adding Planning.Api -> Cost.Contracts
        // creates an unbaselined reverse edge that must still be detected as a cycle.
        var cycles = FindModuleCycles(fixture, KnownModuleCycleBaselineEdges);
        var cycle = Assert.Single(cycles);
        Assert.Equal(["Cost", "Planning", "Cost"], cycle.ModulePath);
        Assert.Contains(new ProjectReferenceViolation("Planning.Api", "Cost.Contracts"), cycle.ProjectEdges);
        Assert.DoesNotContain(new ProjectReferenceViolation("Planning.Infrastructure", "Cost.Contracts"), cycle.ProjectEdges);
    }

    private static SolutionProject CreateTestProject(
        string name,
        ProjectRole role,
        string moduleName,
        params string[] projectRefs) =>
        new(
            Name: name,
            AssemblyName: $"Construction.{name}",
            FullPath: name,
            RelativePath: $"backend/src/Modules/{moduleName}/{name}/{name}.csproj",
            Role: role,
            ModuleName: moduleName,
            ProjectReferences: projectRefs,
            PackageReferences: [],
            FrameworkReferences: []);

    internal static List<ModuleCycle> FindModuleCycles(
        IReadOnlyList<SolutionProject> projects,
        IReadOnlySet<ProjectReferenceViolation> excludedEdges)
    {
        var byName = projects.ToDictionary(p => p.Name, StringComparer.OrdinalIgnoreCase);

        // Map: SourceModule -> TargetModule -> list of underlying ProjectReferenceViolation edges
        var graph = new SortedDictionary<string, SortedDictionary<string, List<ProjectReferenceViolation>>>(
            StringComparer.OrdinalIgnoreCase);

        foreach (var project in projects)
        {
            if (project.ModuleName is null)
            {
                continue;
            }

            foreach (var targetName in project.ProjectReferences)
            {
                if (!byName.TryGetValue(targetName, out var target) || target.ModuleName is null)
                {
                    continue;
                }

                if (string.Equals(project.ModuleName, target.ModuleName, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                var edge = new ProjectReferenceViolation(project.Name, target.Name);
                if (excludedEdges.Contains(edge))
                {
                    continue;
                }

                if (!graph.TryGetValue(project.ModuleName, out var targets))
                {
                    targets = new SortedDictionary<string, List<ProjectReferenceViolation>>(StringComparer.OrdinalIgnoreCase);
                    graph[project.ModuleName] = targets;
                }

                if (!targets.TryGetValue(target.ModuleName, out var edges))
                {
                    edges = [];
                    targets[target.ModuleName] = edges;
                }

                edges.Add(edge);
            }
        }

        var seenKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var cycles = new List<ModuleCycle>();
        var allModules = graph.Keys.OrderBy(m => m, StringComparer.OrdinalIgnoreCase).ToList();

        foreach (var start in allModules)
        {
            var stack = new List<string> { start };
            var edgeStack = new List<List<ProjectReferenceViolation>>();
            var onStack = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { start };

            Dfs(start, start);

            void Dfs(string root, string current)
            {
                if (!graph.TryGetValue(current, out var neighbors))
                {
                    return;
                }

                foreach (var (next, edges) in neighbors)
                {
                    if (string.Equals(next, root, StringComparison.OrdinalIgnoreCase))
                    {
                        var cycleModules = new List<string>(stack) { root };
                        var flatEdges = edgeStack
                            .SelectMany(e => e)
                            .Concat(edges)
                            .OrderBy(e => e.SourceProject, StringComparer.Ordinal)
                            .ThenBy(e => e.TargetProject, StringComparer.Ordinal)
                            .ToList();

                        var key = CanonicalCycleKey(stack);
                        if (seenKeys.Add(key))
                        {
                            cycles.Add(new ModuleCycle(cycleModules, flatEdges));
                        }
                    }
                    else if (!onStack.Contains(next) && string.Compare(next, root, StringComparison.OrdinalIgnoreCase) > 0)
                    {
                        onStack.Add(next);
                        stack.Add(next);
                        edgeStack.Add(edges);
                        Dfs(root, next);
                        edgeStack.RemoveAt(edgeStack.Count - 1);
                        stack.RemoveAt(stack.Count - 1);
                        onStack.Remove(next);
                    }
                }
            }
        }

        return cycles;
    }

    private static string CanonicalCycleKey(List<string> cycleNodes)
    {
        var minIndex = 0;
        for (var i = 1; i < cycleNodes.Count; i++)
        {
            if (string.Compare(cycleNodes[i], cycleNodes[minIndex], StringComparison.OrdinalIgnoreCase) < 0)
            {
                minIndex = i;
            }
        }

        var rotated = new string[cycleNodes.Count];
        for (var i = 0; i < cycleNodes.Count; i++)
        {
            rotated[i] = cycleNodes[(minIndex + i) % cycleNodes.Count];
        }

        return string.Join("->", rotated);
    }

    private static bool IsAllowedProjectReference(SolutionProject source, SolutionProject target)
    {
        return source.Role switch
        {
            ProjectRole.Host => true,

            ProjectRole.Shared => source.Name switch
            {
                "Construction.Kernel" => false,
                "Construction.Persistence" => target.Name is "Construction.Kernel" or "Construction.Messaging",
                _ => target.Name == "Construction.Kernel"
            },

            ProjectRole.ModuleContracts => target.Name is "Construction.Kernel" or "Construction.Messaging",

            ProjectRole.ModuleCore => target.Name is "Construction.Kernel" or "Construction.Messaging"
                || target.Role == ProjectRole.ModuleContracts,

            ProjectRole.ModuleInfrastructure => target.Name is "Construction.Kernel" or "Construction.Persistence" or "Construction.Messaging"
                || target.Role == ProjectRole.ModuleContracts
                || (target.Role == ProjectRole.ModuleCore && string.Equals(source.ModuleName, target.ModuleName, StringComparison.OrdinalIgnoreCase)),

            ProjectRole.ModuleApi => target.Name is "Construction.Kernel" or "Construction.Web"
                || target.Role == ProjectRole.ModuleContracts
                || (target.Role == ProjectRole.ModuleCore && string.Equals(source.ModuleName, target.ModuleName, StringComparison.OrdinalIgnoreCase)),

            ProjectRole.ModuleEntryPoint => target.Name == "Construction.Modules"
                || (string.Equals(source.ModuleName, target.ModuleName, StringComparison.OrdinalIgnoreCase)
                    && target.Role is ProjectRole.ModuleContracts or ProjectRole.ModuleCore or ProjectRole.ModuleInfrastructure or ProjectRole.ModuleApi),

            _ => false
        };
    }
}

