using System.Text.RegularExpressions;
using Xunit;

namespace Construction.Architecture.Tests;

/// <summary>
/// Enforces PLT-112 / Spec 20 §10 CODEOWNERS presence, syntax validity, and required folder coverage
/// without requiring live GitHub API calls or rejecting documented unresolved team placeholders.
/// </summary>
public sealed partial class CodeownersTests
{
    private sealed record CodeownersRule(int LineNumber, string Pattern, IReadOnlyList<string> Owners);

    [Fact]
    public void Codeowners_Exists_HasValidSyntax_AndCoversRequiredPaths()
    {
        var codeownersPath = Path.Combine(SolutionInventory.RepoRoot, ".github", "CODEOWNERS");
        Assert.True(File.Exists(codeownersPath), $"Expected CODEOWNERS file at '{codeownersPath}'.");

        var rules = ParseRules(File.ReadAllLines(codeownersPath));
        Assert.NotEmpty(rules);

        // Verify required architectural & governance paths have an explicit owner entry.
        AssertHasRuleForPath(rules, "/backend/tests/Architecture.Tests/");
        AssertHasRuleForPath(rules, "/backend/src/Shared/");
        AssertHasRuleForPath(rules, "/backend/src/Host/");
        AssertHasRuleForPath(rules, "**/*.Contracts/");

        // Every active module directory under backend/src/Modules/ (containing at least one .csproj) must have a CODEOWNERS entry.
        var modulesRoot = Path.Combine(SolutionInventory.RepoRoot, "backend", "src", "Modules");
        var moduleDirs = Directory.GetDirectories(modulesRoot)
            .Where(d => Directory.EnumerateFiles(d, "*.csproj", SearchOption.AllDirectories).Any())
            .Select(Path.GetFileName)
            .Where(name => !string.IsNullOrWhiteSpace(name))
            .OrderBy(name => name, StringComparer.Ordinal)
            .ToList();

        Assert.NotEmpty(moduleDirs);

        foreach (var moduleDir in moduleDirs)
        {
            AssertHasRuleForPath(rules, $"/backend/src/Modules/{moduleDir}/");
        }
    }

    private static void AssertHasRuleForPath(IReadOnlyList<CodeownersRule> rules, string expectedPath)
    {
        var matched = rules.Any(r => string.Equals(r.Pattern, expectedPath, StringComparison.Ordinal));
        Assert.True(matched, $"Missing CODEOWNERS entry for required path '{expectedPath}'.");
    }

    private static List<CodeownersRule> ParseRules(string[] lines)
    {
        var rules = new List<CodeownersRule>();

        for (var i = 0; i < lines.Length; i++)
        {
            var raw = lines[i].Trim();
            if (string.IsNullOrEmpty(raw) || raw.StartsWith('#'))
            {
                continue;
            }

            var tokens = WhitespaceSplitRegex().Split(raw);
            var firstOwnerIdx = Array.FindIndex(tokens, t => t.StartsWith('@'));
            Assert.True(
                firstOwnerIdx >= 1,
                $"CODEOWNERS line {i + 1} must contain at least one path pattern followed by at least one @owner: '{raw}'.");

            var patterns = tokens[..firstOwnerIdx];
            var owners = tokens[firstOwnerIdx..];

            foreach (var owner in owners)
            {
                Assert.True(
                    OwnerHandleRegex().IsMatch(owner),
                    $"CODEOWNERS line {i + 1} has invalid owner token '{owner}' (expected @handle or @org/team).");
            }

            foreach (var pattern in patterns)
            {
                rules.Add(new CodeownersRule(i + 1, pattern, owners));
            }
        }

        return rules;
    }

    [GeneratedRegex(@"\s+", RegexOptions.Compiled)]
    private static partial Regex WhitespaceSplitRegex();

    [GeneratedRegex(@"^@[a-zA-Z0-9][a-zA-Z0-9._-]*(/[a-zA-Z0-9._-]+)?$", RegexOptions.Compiled)]
    private static partial Regex OwnerHandleRegex();
}

