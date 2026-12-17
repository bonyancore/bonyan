using System.Text.RegularExpressions;
using Xunit;

namespace Construction.Platform.Domain.Tests.Identity;

/// <summary>
/// PLT-107 Finding 2 evidence: BR-PLT-04 (Spec 01 §6.1) requires at least one active tenant_admin.
/// The only production mutation path that can demote/deactivate an admin is
/// RoleService.AssignUserRolesAsync, which takes the tenant_admin FOR UPDATE lock. These guards fail the
/// build if any other production code starts changing user status, deleting users, or deleting
/// user_roles without being reviewed against that lock (handoff: PLT-E1 user lifecycle endpoints).
/// </summary>
public sealed class LastTenantAdminMutationPathGuardTests
{
    private static string FindBackendSrc()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            var candidate = Path.Combine(dir.FullName, "backend", "src");
            if (Directory.Exists(candidate))
            {
                return candidate;
            }

            dir = dir.Parent;
        }

        throw new DirectoryNotFoundException("backend/src not found from " + AppContext.BaseDirectory);
    }

    private static IEnumerable<(string File, string Text)> ProductionSources() =>
        Directory.EnumerateFiles(FindBackendSrc(), "*.cs", SearchOption.AllDirectories)
            .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}")
                        && !f.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}")
                        && !f.Contains($"{Path.DirectorySeparatorChar}Migrations{Path.DirectorySeparatorChar}"))
            .Select(f => (f, File.ReadAllText(f)));

    /// <summary>
    /// The Core module's Party aggregate has its own Deactivate/Reactivate members. Core does not
    /// reference Platform.Core, so it cannot reach the User entity at all; the guard must not treat a
    /// same-named member on an unrelated aggregate as a user lifecycle mutation.
    /// </summary>
    private static bool IsUnrelatedCoreAggregate(string file) =>
        file.EndsWith(Path.Combine("Core", "Core.Core", "Domain", "Parties", "Party.cs"), StringComparison.Ordinal)
        || file.EndsWith(Path.Combine("Core", "Core.Infrastructure", "Application", "PartyService.cs"), StringComparison.Ordinal)
        || file.EndsWith(Path.Combine("Core", "Core.Infrastructure", "Application", "PartyBankAccountService.cs"), StringComparison.Ordinal)
        || file.EndsWith(Path.Combine("Core", "Core.Infrastructure", "Application", "MaterialService.cs"), StringComparison.Ordinal)
        // TradeTemplate has its own Reactivate/Deactivate members; it is not a platform User.
        || file.EndsWith(Path.Combine("Core", "Core.Core", "Domain", "Trades", "TradeTemplate.cs"), StringComparison.Ordinal)
        || file.EndsWith(Path.Combine("Core", "Core.Infrastructure", "Application", "TradeService.cs"), StringComparison.Ordinal);

    [Fact]
    public void NoProductionCode_CallsUserDeactivateOrReactivate_OutsideDomainEntity()
    {
        // Word boundaries matter: DeactivateContact/DeactivateBankAccount are different members and
        // must not be reported as user lifecycle calls.
        var pattern = new Regex(@"\.\s*(Deactivate|Reactivate)\s*\(", RegexOptions.Compiled);
        var offenders = ProductionSources()
            .Where(s => !s.File.EndsWith(Path.Combine("Domain", "Identity", "User.cs"), StringComparison.Ordinal))
            .Where(s => !IsUnrelatedCoreAggregate(s.File))
            .Where(s => pattern.IsMatch(s.Text))
            .Select(s => s.File)
            .ToList();

        Assert.True(offenders.Count == 0,
            "User.Deactivate/Reactivate is called from production code without the tenant_admin FOR UPDATE guard: "
            + string.Join(", ", offenders));
    }

    [Fact]
    public void NoProductionCode_DeletesUsersOrWritesUserStatusDirectly()
    {
        var patterns = new[]
        {
            new Regex(@"Users\s*\.\s*(Remove|RemoveRange)\s*\(", RegexOptions.Compiled),
            new Regex(@"Users\s*\.[^;]*\.(ExecuteDelete|ExecuteUpdate)(Async)?\s*\(", RegexOptions.Compiled | RegexOptions.Singleline),
            new Regex(@"(UPDATE|DELETE\s+FROM)\s+platform\.users", RegexOptions.Compiled | RegexOptions.IgnoreCase)
        };

        var offenders = ProductionSources()
            .Where(s => patterns.Any(p => p.IsMatch(s.Text)))
            .Select(s => s.File)
            .ToList();

        Assert.True(offenders.Count == 0,
            "Production code mutates/deletes platform.users outside the reviewed last-admin guard: " + string.Join(", ", offenders));
    }

    [Fact]
    public void UserRoles_AreRemovedOnlyByAssignUserRoles_UnderTheTenantAdminRowLock()
    {
        var removeUserRoles = new Regex(@"UserRoles\s*\.\s*(Remove|RemoveRange)\s*\(", RegexOptions.Compiled);
        var files = ProductionSources().Where(s => removeUserRoles.IsMatch(s.Text)).ToList();

        var only = Assert.Single(files);
        Assert.EndsWith("RoleService.cs", only.File);

        // The single removal site must sit after the FOR UPDATE lock acquisition in the same file.
        var lockIdx = only.Text.IndexOf("code = 'tenant_admin' FOR UPDATE", StringComparison.Ordinal);
        var removeIdx = removeUserRoles.Match(only.Text).Index;
        Assert.True(lockIdx > 0 && lockIdx < removeIdx, "UserRoles removal must follow the tenant_admin FOR UPDATE lock.");
        Assert.Single(removeUserRoles.Matches(only.Text));
    }
}
