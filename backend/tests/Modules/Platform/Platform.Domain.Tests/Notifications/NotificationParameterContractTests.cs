using System.Text.RegularExpressions;
using Construction.Platform.Core.Domain.Notifications;
using Xunit;

namespace Construction.Platform.Domain.Tests.Notifications;

public sealed partial class NotificationParameterContractTests
{
    [Fact]
    public void Registry_CoversEverySeededMigrationTemplate_WithExactPlaceholders()
    {
        var migrationsDir = FindMigrationsDirectory();
        var discovered = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);

        foreach (var file in Directory.GetFiles(migrationsDir, "*.cs").OrderBy(f => f, StringComparer.Ordinal))
        {
            var text = File.ReadAllText(file);
            if (!text.Contains("notification_templates", StringComparison.Ordinal))
            {
                continue;
            }

            foreach (Match match in TemplateInsertRegex().Matches(text))
            {
                var code = match.Groups[1].Value;
                var subject = match.Groups[2].Value;
                var body = match.Groups[3].Value;
                var placeholders = NotificationRules.ExtractPlaceholders($"{subject}\n{body}");

                if (!discovered.TryGetValue(code, out var set))
                {
                    set = new HashSet<string>(StringComparer.Ordinal);
                    discovered[code] = set;
                }

                foreach (var p in placeholders)
                {
                    set.Add(p);
                }
            }
        }

        Assert.NotEmpty(discovered);

        // Every seeded template code must be registered with matching parameter contracts.
        foreach (var (code, migrationParams) in discovered.OrderBy(kv => kv.Key, StringComparer.Ordinal))
        {
            Assert.True(
                NotificationTemplateParameterRegistry.TryGetAllowedParameters(code, out var registered),
                $"Template '{code}' exists in migrations but is missing from NotificationTemplateParameterRegistry.");

            var registeredSet = new HashSet<string>(registered, StringComparer.Ordinal);
            var missingFromRegistry = migrationParams.Except(registeredSet, StringComparer.Ordinal).OrderBy(x => x).ToArray();
            var extraInRegistry = registeredSet.Except(migrationParams, StringComparer.Ordinal).OrderBy(x => x).ToArray();

            Assert.True(
                missingFromRegistry.Length == 0 && extraInRegistry.Length == 0,
                $"Parameter mismatch for template '{code}'. Missing: [{string.Join(", ", missingFromRegistry)}], Extra: [{string.Join(", ", extraInRegistry)}].");
        }

        // No stale template codes should remain in the registry without a migration definition.
        foreach (var registeredCode in NotificationTemplateParameterRegistry.RegisteredCodes)
        {
            Assert.True(
                discovered.ContainsKey(registeredCode),
                $"Registered template '{registeredCode}' has no corresponding seeded migration definition.");
        }
    }

    [Fact]
    public void EveryRegisteredTemplate_ValidatesAllAllowedParameters_AndRejectsUnknownInSubjectAndBody()
    {
        foreach (var code in NotificationTemplateParameterRegistry.RegisteredCodes)
        {
            Assert.True(NotificationTemplateParameterRegistry.TryGetAllowedParameters(code, out var allowed));

            // Valid newly introduced subset (even if absent from an older version) must pass.
            var subjectValid = allowed.Count > 0 ? $"Notice {{{{{allowed.First()}}}}}" : "Notice";
            var bodyValid = string.Join(" ", allowed.Select(p => $"{{{{{p}}}}}"));
            if (string.IsNullOrWhiteSpace(bodyValid))
            {
                bodyValid = "Static message body";
            }

            Assert.True(
                NotificationRules.ValidateTemplateContent(subjectValid, bodyValid, allowed).IsSuccess,
                $"Expected valid contract parameters for '{code}' to pass validation.");

            // Unknown placeholder in subject must be rejected.
            Assert.True(
                NotificationRules.ValidateTemplateContent("Bad {{__unknown_subject__}}", bodyValid, allowed).IsFailure,
                $"Expected unknown subject placeholder for '{code}' to be rejected.");

            // Unknown placeholder in body must be rejected.
            Assert.True(
                NotificationRules.ValidateTemplateContent(subjectValid, $"{bodyValid} {{{{__unknown_body__}}}}", allowed).IsFailure,
                $"Expected unknown body placeholder for '{code}' to be rejected.");

            // Missing required parameter must be detected.
            if (allowed.Count > 0)
            {
                var emptyParams = new Dictionary<string, object?>();
                var missing = NotificationRules.MissingParameters(allowed, emptyParams);
                Assert.Equal(allowed.Count, missing.Count);
            }
        }
    }

    [Fact]
    public void AuthorizationPolicy_SeparatesResourceScopedAndDirectRecipientNotifications()
    {
        var noPermissions = new HashSet<string>(StringComparer.Ordinal);
        var budgetOnly = new HashSet<string>(StringComparer.Ordinal) { "cost.budget.view" };

        // Resource-scoped notification requires its permission.
        Assert.False(NotificationAuthorizationPolicy.IsAuthorized("cost.budget_approved", noPermissions));
        Assert.True(NotificationAuthorizationPolicy.IsAuthorized("cost.budget_approved", budgetOnly));
        Assert.False(NotificationAuthorizationPolicy.IsAuthorized("prc.purchase_order.issued", budgetOnly));

        // Direct-recipient / platform notifications remain visible without resource permissions.
        Assert.True(NotificationAuthorizationPolicy.IsAuthorized("approval.requested", noPermissions));
        Assert.True(NotificationAuthorizationPolicy.IsAuthorized("file.available", noPermissions));
        Assert.True(NotificationAuthorizationPolicy.IsAuthorized("platform.user_invited", noPermissions));
        Assert.True(NotificationAuthorizationPolicy.IsAuthorized("digest.daily", noPermissions));

        // Blocked list contains exactly the unpermitted resource-scoped templates.
        var blocked = NotificationAuthorizationPolicy.GetBlockedTemplateCodes(budgetOnly);
        Assert.DoesNotContain("cost.budget_approved", blocked);
        Assert.DoesNotContain("cost.budget_revised", blocked);
        Assert.Contains("prc.purchase_order.issued", blocked);
        Assert.Contains("cash.shortfall_detected", blocked);
    }

    [Fact]
    public void AuthorizationPolicy_DeniesUnknownAndUnregisteredTemplateCodes()
    {
        var somePermissions = new HashSet<string>(StringComparer.Ordinal)
        {
            "cost.budget.view",
            "cash.forecast.view",
            "procurement.purchase_order.view",
            "platform.project.view_all"
        };

        Assert.False(NotificationAuthorizationPolicy.IsAuthorized(null, somePermissions));
        Assert.False(NotificationAuthorizationPolicy.IsAuthorized(string.Empty, somePermissions));
        Assert.False(NotificationAuthorizationPolicy.IsAuthorized("   ", somePermissions));
        Assert.False(NotificationAuthorizationPolicy.IsAuthorized("unknown.template", somePermissions));
        Assert.False(NotificationAuthorizationPolicy.IsAuthorized("plt209.does_not_exist", somePermissions));

        var allowed = NotificationAuthorizationPolicy.GetAllowedTemplateCodes(somePermissions);
        Assert.DoesNotContain("unknown.template", allowed);
        Assert.DoesNotContain("plt209.does_not_exist", allowed);
        Assert.Contains("cost.budget_approved", allowed);
        Assert.Contains("file.available", allowed);
    }

    [Fact]
    public void AuthorizationPolicy_ClassifiesEveryRegisteredTemplateExplicitly()
    {
        var noPermissions = new HashSet<string>(StringComparer.Ordinal);
        var allowedWithoutPermissions = NotificationAuthorizationPolicy.GetAllowedTemplateCodes(noPermissions);

        foreach (var code in NotificationTemplateParameterRegistry.RegisteredCodes)
        {
            Assert.True(
                NotificationAuthorizationPolicy.TryGetClassification(code, out var classification),
                $"Registered template '{code}' is missing an explicit authorization classification.");

            if (classification == NotificationTemplateClassification.ResourceScoped)
            {
                Assert.True(
                    NotificationAuthorizationPolicy.TemplatePermissions.TryGetValue(code, out var permission),
                    $"Resource-scoped template '{code}' is missing its required permission mapping.");
                Assert.False(string.IsNullOrWhiteSpace(permission));
                Assert.False(NotificationAuthorizationPolicy.IsAuthorized(code, noPermissions));
                Assert.DoesNotContain(code, allowedWithoutPermissions);
                Assert.True(NotificationAuthorizationPolicy.IsAuthorized(
                    code, new HashSet<string>(StringComparer.Ordinal) { permission! }));
            }
            else
            {
                Assert.Equal(NotificationTemplateClassification.DirectRecipient, classification);
                Assert.False(NotificationAuthorizationPolicy.TemplatePermissions.ContainsKey(code));
                Assert.True(NotificationAuthorizationPolicy.IsAuthorized(code, noPermissions));
                Assert.Contains(code, allowedWithoutPermissions);
            }
        }

        foreach (var code in NotificationAuthorizationPolicy.DirectRecipientTemplateCodes)
        {
            Assert.True(
                NotificationTemplateParameterRegistry.TryGetAllowedParameters(code, out _),
                $"Authorization policy references unregistered direct-recipient template '{code}'.");
        }
    }

    [Fact]
    public void AuthorizationPolicy_MapsOnlyNonEmptyPermissionCodes()
    {
        foreach (var (templateCode, permissionCode) in NotificationAuthorizationPolicy.TemplatePermissions)
        {
            Assert.True(
                NotificationTemplateParameterRegistry.TryGetAllowedParameters(templateCode, out _),
                $"Authorization policy references unregistered template '{templateCode}'.");
            Assert.False(string.IsNullOrWhiteSpace(permissionCode));
        }
    }

    private static string FindMigrationsDirectory()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            var candidate = Path.Combine(
                dir.FullName,
                "src", "Modules", "Platform", "Platform.Infrastructure", "Persistence", "Migrations");
            if (Directory.Exists(candidate))
            {
                return candidate;
            }
            dir = dir.Parent;
        }

        throw new DirectoryNotFoundException("Could not locate Platform.Infrastructure Migrations directory.");
    }

    [GeneratedRegex(
        @"\(gen_random_uuid\(\),\s*NULL,\s*'([^']+)',\s*'[^']+',\s*'[^']+',\s*1,\s*'active',\s*((?:'[^']*'|NULL)),\s*'([^']*)'",
        RegexOptions.Singleline | RegexOptions.CultureInvariant)]
    private static partial Regex TemplateInsertRegex();
}
