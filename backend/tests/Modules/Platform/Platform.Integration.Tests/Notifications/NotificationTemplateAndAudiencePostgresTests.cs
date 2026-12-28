using Construction.Platform.Core.Domain.Notifications;
using Construction.Platform.Infrastructure.Notifications;
using Microsoft.Extensions.Configuration;
using Npgsql;
using Xunit;

namespace Construction.Platform.Integration.Tests.Notifications;

/// <summary>
/// PLT-209 Phase 3 and 4 on real PostgreSQL: the new template rows exist in both locales and every
/// placeholder they use is a parameter the handler always supplies; and the audience resolver
/// returns the tenant's active users who hold the permission, and nobody else.
/// </summary>
public sealed class NotificationTemplateAndAudiencePostgresTests(PlatformPostgresFixture fixture)
    : IClassFixture<PlatformPostgresFixture>
{
    private static readonly string[] NewTemplateCodes =
    [
        "approval.approved", "approval.rejected",
        "cost.budget_approved", "cost.budget_revised",
        "cash.forecast_refreshed", "cash.shortfall_detected",
        "con.guarantee.expiring", "con.guarantee.expired",
        "prc.purchase_order.issued", "prc.purchase_order.changed",
        "prc.purchase_request.approved", "prc.purchase_request.cancelled",
        "prc.supplier_invoice.disputed", "prc.supplier_invoice.posted",
        "prc.payment_scheduled", "prc.goods_receipt.posted",
        "plan.site_request.confirmed", "plan.site_request.completed", "plan.site_request.cancelled"
    ];

    [PostgresFact]
    public async Task T01_EveryNewTemplateExistsInArabicAndEnglish_AndRendersWithTheHandlerParameters()
    {
        var samples = new Dictionary<string, Dictionary<string, object?>>(StringComparer.Ordinal)
        {
            ["approval.approved"] = Params(("recordType", "PO"), ("recordNumber", "PO-1"), ("amount", 10m), ("currency", "EGP")),
            ["approval.rejected"] = Params(("recordType", "PO"), ("recordNumber", "PO-1"), ("amount", 10m), ("currency", "EGP")),
            ["cost.budget_approved"] = Params(("version", 1), ("amount", 10m), ("currency", "EGP")),
            ["cost.budget_revised"] = Params(("version", 2), ("previousVersion", 1), ("amount", 10m), ("currency", "EGP")),
            ["cash.forecast_refreshed"] = Params(("startWeek", "2026-12-14"), ("weeks", 13), ("lowestBalance", 10m), ("deficitWeeks", 0)),
            ["cash.shortfall_detected"] = Params(("firstShortfallWeek", "2026-12-21"), ("shortfallWeekCount", 2), ("lowestBalance", -5m), ("floorAmount", 0m)),
            ["con.guarantee.expiring"] = Params(("no", "G-1"), ("days", 7)),
            ["con.guarantee.expired"] = Params(("no", "G-1"), ("expiryDate", "2026-12-27")),
            ["prc.purchase_order.issued"] = Params(("number", "PO-1"), ("amount", 10m), ("currency", "EGP")),
            ["prc.purchase_order.changed"] = Params(("kind", "amendment"), ("version", 2)),
            ["prc.purchase_request.approved"] = Params(("number", "PR-1")),
            ["prc.purchase_request.cancelled"] = Params(("number", "PR-1")),
            ["prc.supplier_invoice.disputed"] = Params(("number", "INV-1"), ("reason", "Quantity mismatch")),
            ["prc.supplier_invoice.posted"] = Params(("number", "INV-1"), ("amount", 10m), ("currency", "EGP"), ("dueDate", "2027-01-26")),
            ["prc.payment_scheduled"] = Params(("paymentNumber", "PAY-1"), ("date", "2027-01-05"), ("amount", 10m), ("currency", "EGP")),
            ["prc.goods_receipt.posted"] = Params(("number", "GRN-1"), ("date", "2026-12-27"), ("amount", 10m)),
            ["plan.site_request.confirmed"] = Params(("number", "SR-1"), ("date", "2027-01-05")),
            ["plan.site_request.completed"] = Params(("number", "SR-1")),
            ["plan.site_request.cancelled"] = Params(("number", "SR-1"))
        };

        await using var connection = new NpgsqlConnection(fixture.AdminConnectionString);
        await connection.OpenAsync();

        foreach (var code in NewTemplateCodes)
        {
            await using var command = connection.CreateCommand();
            command.CommandText = """
                SELECT locale, subject, body
                FROM platform.notification_templates
                WHERE tenant_id IS NULL AND code = @code AND status = 'active';
                """;
            command.Parameters.AddWithValue("code", code);

            var locales = new List<string>();
            var bodies = new List<string>();
            await using (var reader = await command.ExecuteReaderAsync())
            {
                while (await reader.ReadAsync())
                {
                    locales.Add(reader.GetString(0));
                    bodies.Add((reader.IsDBNull(1) ? string.Empty : reader.GetString(1)) + " " + reader.GetString(2));
                }
            }

            Assert.Contains("ar", locales);
            Assert.Contains("en", locales);

            foreach (var body in bodies)
            {
                Assert.Empty(NotificationRules.MissingParameters(
                    Placeholders(body), samples[code]));
                Assert.NotEmpty(NotificationRules.Render(body, samples[code], html: false));
            }
        }
    }

    [PostgresFact]
    public async Task T02_AudienceResolver_ReturnsOnlyActiveUsersHoldingThePermissionInThatTenant()
    {
        var tenant = Guid.CreateVersion7();
        var otherTenant = Guid.CreateVersion7();
        var role = Guid.CreateVersion7();
        var inactiveUserRole = Guid.CreateVersion7();
        var allowed = Guid.CreateVersion7();
        var otherTenantUser = Guid.CreateVersion7();
        const string permission = "cost.budget.view";

        await using var connection = new NpgsqlConnection(fixture.AdminConnectionString);
        await connection.OpenAsync();

        await SeedTenantAsync(connection, tenant, $"t-{tenant:N}");
        await SeedTenantAsync(connection, otherTenant, $"t-{otherTenant:N}");
        await SeedUserAsync(connection, tenant, allowed, "active");
        await SeedUserAsync(connection, tenant, inactiveUserRole, "deactivated");
        await SeedUserAsync(connection, otherTenant, otherTenantUser, "active");

        await using (var roleCommand = connection.CreateCommand())
        {
            roleCommand.CommandText = """
                INSERT INTO platform.roles (id, tenant_id, code, name_ar, name_en)
                VALUES (@id, @tenantId, 'cost_viewer', 'مراجع تكلفة', 'Cost viewer');
                """;
            roleCommand.Parameters.AddWithValue("id", role);
            roleCommand.Parameters.AddWithValue("tenantId", tenant);
            await roleCommand.ExecuteNonQueryAsync();
        }

        await using (var grant = connection.CreateCommand())
        {
            grant.CommandText = """
                INSERT INTO platform.role_permissions (id, tenant_id, role_id, permission_id)
                SELECT gen_random_uuid(), @tenantId, @roleId, p.id
                FROM platform.permissions p WHERE p.code = @code;
                """;
            grant.Parameters.AddWithValue("tenantId", tenant);
            grant.Parameters.AddWithValue("roleId", role);
            grant.Parameters.AddWithValue("code", permission);
            await grant.ExecuteNonQueryAsync();
        }

        foreach (var userId in new[] { allowed, inactiveUserRole })
        {
            await using var assignment = connection.CreateCommand();
            assignment.CommandText = """
                INSERT INTO platform.user_roles (id, tenant_id, user_id, role_id)
                VALUES (gen_random_uuid(), @tenantId, @userId, @roleId);
                """;
            assignment.Parameters.AddWithValue("tenantId", tenant);
            assignment.Parameters.AddWithValue("userId", userId);
            assignment.Parameters.AddWithValue("roleId", role);
            await assignment.ExecuteNonQueryAsync();
        }

        var resolver = new PostgresNotificationAudienceResolver(
            new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:Default"] = fixture.AdminConnectionString
            }).Build());

        var audience = await resolver.ResolveUsersWithPermissionAsync(tenant, permission);

        Assert.Equal([allowed], audience);
        Assert.Empty(await resolver.ResolveUsersWithPermissionAsync(otherTenant, permission));
        Assert.Empty(await resolver.ResolveUsersWithPermissionAsync(tenant, "cost.not_a_permission"));
    }

    private static async Task SeedTenantAsync(NpgsqlConnection connection, Guid id, string code)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = """
            INSERT INTO platform.tenants
                (id, code, name_ar, name_en, status, plan_code, base_currency, time_zone,
                 default_locale, country_code, permissions_version)
            VALUES (@id, @code, 'مستأجر', 'Tenant', 'active', 'starter', 'EGP', 'Africa/Cairo',
                    'ar', 'EG', 0);
            """;
        command.Parameters.AddWithValue("id", id);
        command.Parameters.AddWithValue("code", code);
        await command.ExecuteNonQueryAsync();
    }

    private static async Task SeedUserAsync(NpgsqlConnection connection, Guid tenantId, Guid id, string status)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = """
            INSERT INTO platform.users (id, tenant_id, email, status, password_hash)
            VALUES (@id, @tenantId, @email, @status,
                    CASE WHEN @status = 'active' THEN 'hash' ELSE NULL END);
            """;
        command.Parameters.AddWithValue("id", id);
        command.Parameters.AddWithValue("tenantId", tenantId);
        command.Parameters.AddWithValue("email", $"u-{id:N}@example.test");
        command.Parameters.AddWithValue("status", status);
        await command.ExecuteNonQueryAsync();
    }

    private static Dictionary<string, object?> Params(params (string Key, object? Value)[] items) =>
        items.ToDictionary(item => item.Key, item => item.Value, StringComparer.Ordinal);

    private static string[] Placeholders(string template) =>
        System.Text.RegularExpressions.Regex
            .Matches(template, @"\{\{([A-Za-z0-9_]+)\}\}")
            .Select(match => match.Groups[1].Value)
            .Distinct(StringComparer.Ordinal)
            .ToArray();
}
