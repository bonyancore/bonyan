using System.Reflection;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace Construction.Architecture.Tests;

internal enum ProjectRole
{
    Host,
    Shared,
    ModuleContracts,
    ModuleCore,
    ModuleInfrastructure,
    ModuleApi,
    ModuleEntryPoint
}

internal sealed record SolutionProject(
    string Name,
    string AssemblyName,
    string FullPath,
    string RelativePath,
    ProjectRole Role,
    string? ModuleName,
    IReadOnlyList<string> ProjectReferences,
    IReadOnlyList<string> PackageReferences,
    IReadOnlyList<string> FrameworkReferences);

internal static partial class SolutionInventory
{
    private static readonly Lazy<string> LazyRepoRoot = new(FindRepoRoot);
    private static readonly Lazy<IReadOnlyList<SolutionProject>> LazySrcProjects = new(LoadSrcProjects);

    public static string RepoRoot => LazyRepoRoot.Value;
    public static IReadOnlyList<SolutionProject> SrcProjects => LazySrcProjects.Value;

    public static Assembly LoadAssembly(SolutionProject project)
    {
        var loaded = AppDomain.CurrentDomain.GetAssemblies()
            .FirstOrDefault(a => string.Equals(a.GetName().Name, project.AssemblyName, StringComparison.OrdinalIgnoreCase));
        if (loaded is not null)
        {
            return loaded;
        }

        var dllPath = Path.Combine(AppContext.BaseDirectory, project.AssemblyName + ".dll");
        if (File.Exists(dllPath))
        {
            return Assembly.LoadFrom(dllPath);
        }

        return Assembly.Load(new AssemblyName(project.AssemblyName));
    }

    public static IReadOnlySet<string> GetTransitivePackageReferences(
        SolutionProject project,
        IReadOnlyDictionary<string, SolutionProject> byName)
    {
        var packages = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var visited = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var queue = new Queue<SolutionProject>();
        queue.Enqueue(project);

        while (queue.Count > 0)
        {
            var current = queue.Dequeue();
            if (!visited.Add(current.Name))
            {
                continue;
            }

            foreach (var pkg in current.PackageReferences)
            {
                packages.Add(pkg);
            }

            foreach (var refName in current.ProjectReferences)
            {
                if (byName.TryGetValue(refName, out var target))
                {
                    queue.Enqueue(target);
                }
            }
        }

        return packages;
    }

    public static IReadOnlySet<string> GetTransitiveFrameworkReferences(
        SolutionProject project,
        IReadOnlyDictionary<string, SolutionProject> byName)
    {
        var frameworks = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var visited = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var queue = new Queue<SolutionProject>();
        queue.Enqueue(project);

        while (queue.Count > 0)
        {
            var current = queue.Dequeue();
            if (!visited.Add(current.Name))
            {
                continue;
            }

            foreach (var fw in current.FrameworkReferences)
            {
                frameworks.Add(fw);
            }

            foreach (var refName in current.ProjectReferences)
            {
                if (byName.TryGetValue(refName, out var target))
                {
                    queue.Enqueue(target);
                }
            }
        }

        return frameworks;
    }

    private static string FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            var slnPath = Path.Combine(dir.FullName, "backend", "Construction.sln");
            var codeownersPath = Path.Combine(dir.FullName, ".github", "CODEOWNERS");
            if (File.Exists(slnPath) && File.Exists(codeownersPath))
            {
                return dir.FullName;
            }

            dir = dir.Parent;
        }

        throw new InvalidOperationException(
            $"Could not locate repository root from '{AppContext.BaseDirectory}'.");
    }

    private static SolutionProject[] LoadSrcProjects()
    {
        var srcRoot = Path.Combine(RepoRoot, "backend", "src");
        var csprojPaths = new[]
            {
                Path.Combine(srcRoot, "Host", "Construction.Api", "Construction.Api.csproj"),
                Path.Combine(srcRoot, "Host", "Construction.Worker", "Construction.Worker.csproj")
            }
            .Concat(Directory.EnumerateFiles(Path.Combine(srcRoot, "Shared"), "*.csproj", SearchOption.AllDirectories))
            .Concat(Directory.EnumerateFiles(Path.Combine(srcRoot, "Modules"), "*.csproj", SearchOption.AllDirectories))
            .Where(p => File.Exists(p)
                && !p.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.OrdinalIgnoreCase)
                && !p.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.OrdinalIgnoreCase))
            .Distinct(StringComparer.OrdinalIgnoreCase);

        var projects = new List<SolutionProject>();

        foreach (var fullPath in csprojPaths)
        {
            var name = Path.GetFileNameWithoutExtension(fullPath);
            var relativeToRepo = Path.GetRelativePath(RepoRoot, fullPath).Replace('\\', '/');
            var (role, moduleName) = ClassifyProject(name, relativeToRepo);

            var doc = XDocument.Load(fullPath);
            var assemblyName = name.StartsWith("Construction.", StringComparison.Ordinal)
                ? name
                : $"Construction.{name}";

            var explicitAssemblyName = doc.Descendants("AssemblyName").FirstOrDefault()?.Value?.Trim();
            if (!string.IsNullOrWhiteSpace(explicitAssemblyName))
            {
                assemblyName = explicitAssemblyName;
            }

            var projectRefs = doc.Descendants("ProjectReference")
                .Select(e => e.Attribute("Include")?.Value)
                .Where(v => !string.IsNullOrWhiteSpace(v))
                .Select(v => Path.GetFileNameWithoutExtension(v!.Replace('\\', '/')))
                .OrderBy(v => v, StringComparer.Ordinal)
                .ToArray();

            var packageRefs = doc.Descendants("PackageReference")
                .Select(e => e.Attribute("Include")?.Value)
                .Where(v => !string.IsNullOrWhiteSpace(v))
                .Select(v => v!)
                .OrderBy(v => v, StringComparer.Ordinal)
                .ToArray();

            var frameworkRefs = doc.Descendants("FrameworkReference")
                .Select(e => e.Attribute("Include")?.Value)
                .Where(v => !string.IsNullOrWhiteSpace(v))
                .Select(v => v!)
                .OrderBy(v => v, StringComparer.Ordinal)
                .ToArray();

            projects.Add(new SolutionProject(
                name,
                assemblyName,
                fullPath,
                relativeToRepo,
                role,
                moduleName,
                projectRefs,
                packageRefs,
                frameworkRefs));
        }

        return projects
            .OrderBy(p => p.Name, StringComparer.Ordinal)
            .ToArray();
    }

    private static (ProjectRole Role, string? ModuleName) ClassifyProject(string name, string relativePath)
    {
        if (relativePath.StartsWith("backend/src/Host/", StringComparison.OrdinalIgnoreCase))
        {
            return (ProjectRole.Host, null);
        }

        if (relativePath.StartsWith("backend/src/Shared/", StringComparison.OrdinalIgnoreCase))
        {
            return (ProjectRole.Shared, null);
        }

        if (name.EndsWith(".Contracts", StringComparison.Ordinal))
        {
            return (ProjectRole.ModuleContracts, name[..^".Contracts".Length]);
        }

        if (name.EndsWith(".Core", StringComparison.Ordinal))
        {
            return (ProjectRole.ModuleCore, name[..^".Core".Length]);
        }

        if (name.EndsWith(".Infrastructure", StringComparison.Ordinal))
        {
            return (ProjectRole.ModuleInfrastructure, name[..^".Infrastructure".Length]);
        }

        if (name.EndsWith(".Api", StringComparison.Ordinal))
        {
            return (ProjectRole.ModuleApi, name[..^".Api".Length]);
        }

        if (name.EndsWith(".Module", StringComparison.Ordinal))
        {
            return (ProjectRole.ModuleEntryPoint, name[..^".Module".Length]);
        }

        throw new InvalidOperationException($"Unclassified solution project '{name}' at '{relativePath}'.");
    }

    [GeneratedRegex(@"Project\(""\{[^}]+\}""\)\s*=\s*""[^""]+"",\s*""(?<path>[^""]+\.csproj)""", RegexOptions.Compiled)]
    private static partial Regex SlnProjectRegex();
}

