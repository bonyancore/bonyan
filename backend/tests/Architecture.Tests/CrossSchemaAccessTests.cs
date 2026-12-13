using System.Text;
using System.Text.RegularExpressions;
using Construction.Api;
using Construction.Kernel.Tenancy;
using Construction.Modules;
using Construction.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Construction.Architecture.Tests;

/// <summary>
/// Enforces Spec 20 §4 rule 3 and Spec 00 §2.1 rule 2: modules must never access another module's
/// PostgreSQL schema via raw/interpolated SQL or EF Core table mappings.
///
/// Known static-scan limitations:
/// - Dynamically concatenated schema/table identifiers (e.g. "FROM " + var + ".tenants") cannot
///   be reliably resolved by static string-literal scanning.
/// - Cross-schema SQL embedded inside PostgreSQL stored functions/procedures is not inspected here.
/// - Arbitrary C# expressions inside interpolated holes are not evaluated.
/// </summary>
public sealed partial class CrossSchemaAccessTests
{
    private static readonly HashSet<string> KnownModuleSchemas = new(StringComparer.OrdinalIgnoreCase)
    {
        "platform",
        "core",
        "planning",
        "procurement",
        "cost",
        "cash",
        "docs",
        "contracts",
        "reporting",
        "sourcing",
        "subcontracts"
    };

    public sealed record SqlCrossSchemaViolation(
        string RelativeFilePath,
        string TargetSchema,
        string TargetTable,
        string SqlOperation,
        string NormalizedFingerprint)
    {
        public override string ToString() =>
            $"{RelativeFilePath} [{SqlOperation} -> {TargetSchema}.{TargetTable}] :: {NormalizedFingerprint}";
    }

    /// <summary>
    /// Exact statement-level baseline of the 6 pre-existing cross-schema SQL accesses confirmed in PLT-112 audit.
    /// Each entry is keyed by file, target schema, target table, SQL operation, and normalized statement fingerprint.
    /// Adding any new cross-schema SQL statement (even in the same file/table) or removing a fixed one fails the test.
    /// </summary>
    private static readonly HashSet<SqlCrossSchemaViolation> KnownSqlBaseline =
    [
        // Temporary read of platform.tenants.base_currency pending a Platform.Contracts query interface (CST-202).
        new(
            "backend/src/Modules/Cost/Cost.Infrastructure/Ledger/TenantBaseCurrency.cs",
            "platform",
            "tenants",
            "SELECT_FROM",
            "SELECT base_currency AS \"Value\" FROM platform.tenants WHERE id = {tenantId}"),
        // Temporary read of platform.tenants.time_zone pending a Platform.Contracts query interface (CST-205).
        new(
            "backend/src/Modules/Cost/Cost.Infrastructure/Periods/PlatformTenantTimeZone.cs",
            "platform",
            "tenants",
            "SELECT_FROM",
            "SELECT time_zone AS \"Value\" FROM platform.tenants WHERE id = {tenantId}"),
        // Direct row lock on core.work_packages during progress entry creation/verification (PLN-202).
        new(
            "backend/src/Modules/Planning/Planning.Infrastructure/Progress/ProgressEntryService.cs",
            "core",
            "work_packages",
            "SELECT_FROM",
            "SELECT id AS \"Value\" FROM core.work_packages WHERE id = {workPackageId} FOR UPDATE"),
        // Direct row lock on core.projects during progress entry creation/verification (PLN-202).
        new(
            "backend/src/Modules/Planning/Planning.Infrastructure/Progress/ProgressEntryService.cs",
            "core",
            "projects",
            "SELECT_FROM",
            "SELECT id AS \"Value\" FROM core.projects WHERE id = {projectId} FOR UPDATE"),
        // Direct row lock on core.work_packages during work-package stage setup (PLN-202).
        new(
            "backend/src/Modules/Planning/Planning.Infrastructure/Progress/WorkPackageStageService.cs",
            "core",
            "work_packages",
            "SELECT_FROM",
            "SELECT id AS \"Value\" FROM core.work_packages WHERE id = {id} AND project_id = {projectId} FOR UPDATE"),
        // Direct ADO.NET insert into platform.outbox inside ApprovalOutcomeConsumer (PRC-403).
        new(
            "backend/src/Modules/Procurement/Procurement.Infrastructure/Outbox/ApprovalOutcomeConsumer.cs",
            "platform",
            "outbox",
            "INSERT_INTO",
            "INSERT INTO platform.outbox (id, tenant_id, aggregate_type, aggregate_id, aggregate_version, type, payload, occurred_at, attempts, next_attempt_at, correlation_id, causation_id, actor_id, project_id) VALUES (@id, @tenantId, 'purchase_request', @aggregateId, @aggregateVersion, @type, @payload::jsonb, now(), 0, now(), @correlationId, @causationId, @actorId, @projectId);")
    ];

    [Fact]
    public void Modules_DoNotExecuteCrossSchemaSql_ExceptExactDocumentedBaseline()
    {
        var modulesRoot = Path.Combine(SolutionInventory.RepoRoot, "backend", "src", "Modules");
        Assert.True(Directory.Exists(modulesRoot), $"Modules directory not found at '{modulesRoot}'.");

        var actualViolations = new HashSet<SqlCrossSchemaViolation>();
        var nonBaselineFailures = new List<string>();

        foreach (var moduleDir in Directory.GetDirectories(modulesRoot))
        {
            var moduleName = Path.GetFileName(moduleDir).ToLowerInvariant();
            var csFiles = Directory.EnumerateFiles(moduleDir, "*.cs", SearchOption.AllDirectories)
                .Where(f => !IsBuildArtifactPath(f));

            foreach (var file in csFiles)
            {
                var relPath = Path.GetRelativePath(SolutionInventory.RepoRoot, file).Replace('\\', '/');
                var source = File.ReadAllText(file);

                foreach (var violation in FindCrossSchemaSqlViolations(moduleName, relPath, source))
                {
                    if (!KnownSqlBaseline.Contains(violation))
                    {
                        nonBaselineFailures.Add($"New cross-schema SQL access: {violation}");
                    }

                    actualViolations.Add(violation);
                }
            }
        }

        Assert.True(
            nonBaselineFailures.Count == 0,
            "Prohibited cross-module schema SQL detected:" + Environment.NewLine
            + string.Join(Environment.NewLine, nonBaselineFailures));

        var staleEntries = KnownSqlBaseline
            .Where(b => !actualViolations.Contains(b))
            .OrderBy(b => b.RelativeFilePath, StringComparer.Ordinal)
            .ThenBy(b => b.TargetSchema, StringComparer.Ordinal)
            .ThenBy(b => b.TargetTable, StringComparer.Ordinal)
            .ToList();

        Assert.True(
            staleEntries.Count == 0,
            "Stale SQL baseline entries (statement removed/fixed; remove from KnownSqlBaseline):"
            + Environment.NewLine
            + string.Join(Environment.NewLine, staleEntries));
    }

    [Fact]
    public void ModuleDbContexts_DoNotMapEntitiesToAnotherModulesSchema()
    {
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:Default"] =
                    "Host=localhost;Database=construction;Username=app;Password=app_dev_pw"
            })
            .Build();

        var services = new ServiceCollection();
        services.AddAppModules(config);
        services.AddScoped<ITenantContext, StubTenantContext>();

        using var rootProvider = services.BuildServiceProvider();
        using var scope = rootProvider.CreateScope();
        var sp = scope.ServiceProvider;

        var modules = sp.GetServices<IModule>().ToList();
        Assert.NotEmpty(modules);

        var violations = new List<string>();

        foreach (var module in modules)
        {
            foreach (var migration in module.Migrations)
            {
                Assert.True(
                    typeof(ModuleDbContext).IsAssignableFrom(migration.DbContextType),
                    $"Module '{module.Code}' migration DbContext '{migration.DbContextType.FullName}' must inherit from ModuleDbContext.");

                var dbContext = (DbContext)sp.GetRequiredService(migration.DbContextType);
                foreach (var entityType in dbContext.Model.GetEntityTypes())
                {
                    foreach (var mapping in entityType.GetTableMappings())
                    {
                        var mappedSchema = mapping.Table.Schema ?? migration.Schema;
                        if (string.Equals(mappedSchema, migration.Schema, StringComparison.OrdinalIgnoreCase))
                        {
                            continue;
                        }

                        // Legitimate shared-infrastructure exception: modules write transactional outbox rows
                        // via Construction.Persistence.OutboxMessage mapped to platform.outbox.
                        var isSharedOutbox = entityType.ClrType == typeof(OutboxMessage)
                            && string.Equals(mappedSchema, "platform", StringComparison.OrdinalIgnoreCase)
                            && string.Equals(mapping.Table.Name, "outbox", StringComparison.OrdinalIgnoreCase);
                        if (isSharedOutbox)
                        {
                            continue;
                        }

                        violations.Add(
                            $"Module '{module.Code}' ({migration.DbContextType.Name}) maps entity "
                            + $"'{entityType.ClrType.Name}' to table '{mappedSchema}.{mapping.Table.Name}' "
                            + $"(expected schema '{migration.Schema}').");
                    }
                }
            }
        }

        Assert.True(
            violations.Count == 0,
            "EF Core entities mapped outside their module's declared schema:" + Environment.NewLine
            + string.Join(Environment.NewLine, violations));
    }

    [Fact]
    public void FindCrossSchemaSqlViolations_SkipsCharLiteralsIncludingDoubleQuoteAndEscapes()
    {
        const string source = """
            public class Sample
            {
                private const char Quote = '"';
                private const char EscapedQuote = '\'';
                private const char Backslash = '\\';
                // SELECT id FROM core.projects
                /* UPDATE core.work_packages SET name = 'x' */
                public string Query => "SELECT id FROM core.work_packages";
            }
            """;

        var violations = FindCrossSchemaSqlViolations("planning", "Sample.cs", source);
        var v = Assert.Single(violations);
        Assert.Equal("core", v.TargetSchema);
        Assert.Equal("work_packages", v.TargetTable);
        Assert.Equal("SELECT_FROM", v.SqlOperation);
        Assert.Equal("SELECT id FROM core.work_packages", v.NormalizedFingerprint);
    }

    [Fact]
    public void FindCrossSchemaSqlViolations_PreservesWhitespaceEscapesInRegularStrings()
    {
        const string source = """
            public class Sample
            {
                public string Query => "SELECT id\n\tFROM\r\ncore.projects";
            }
            """;

        var violations = FindCrossSchemaSqlViolations("planning", "Sample.cs", source);
        var v = Assert.Single(violations);
        Assert.Equal("core", v.TargetSchema);
        Assert.Equal("projects", v.TargetTable);
        Assert.Equal("SELECT_FROM", v.SqlOperation);
    }

    [Theory]
    [InlineData("""
        "SELECT id FROM \"core\".\"work_packages\""
        """)]
    [InlineData("""
        "SELECT id FROM \"core\".work_packages"
        """)]
    [InlineData("""
        "SELECT id FROM core.\"work_packages\""
        """)]
    public void FindCrossSchemaSqlViolations_DetectsQuotedPostgreSqlIdentifiers(string literalExpr)
    {
        var source = $"public class Sample {{ public string Q => {literalExpr}; }}";

        var violations = FindCrossSchemaSqlViolations("planning", "Sample.cs", source);
        var v = Assert.Single(violations);
        Assert.Equal("core", v.TargetSchema);
        Assert.Equal("work_packages", v.TargetTable);
        Assert.Equal("SELECT_FROM", v.SqlOperation);
    }

    [Fact]
    public void FindCrossSchemaSqlViolations_DetectsMergeIntoOperation()
    {
        const string source = """
            public class Sample
            {
                public string Q => "MERGE INTO core.work_packages AS t USING src AS s ON t.id = s.id WHEN MATCHED THEN UPDATE SET name = s.name;";
            }
            """;

        var violations = FindCrossSchemaSqlViolations("planning", "Sample.cs", source);
        var v = Assert.Single(violations);
        Assert.Equal("core", v.TargetSchema);
        Assert.Equal("work_packages", v.TargetTable);
        Assert.Equal("MERGE_INTO", v.SqlOperation);
    }

    [Fact]
    public void FindCrossSchemaSqlViolations_IgnoresSqlStringValuesAndSqlComments()
    {
        const string source = """
            public class Sample
            {
                public string Q => @"
                    -- SELECT id FROM core.projects
                    /* JOIN core.work_packages ON true */
                    UPDATE cost.ledgers
                    SET notes = 'copied from core.projects and INSERT INTO platform.tenants'
                    WHERE note <> 'it''s from core.work_packages';
                ";
            }
            """;

        var violations = FindCrossSchemaSqlViolations("cost", "Sample.cs", source);
        Assert.Empty(violations);
    }

    [Fact]
    public void FindCrossSchemaSqlViolations_DetectsAdjacentPlusConcatenatedLiterals()
    {
        const string source = """
            public class Sample
            {
                public string Q => "SELECT id FROM " + "core.projects" + " WHERE active = true";
            }
            """;

        var violations = FindCrossSchemaSqlViolations("planning", "Sample.cs", source);
        var v = Assert.Single(violations);
        Assert.Equal("core", v.TargetSchema);
        Assert.Equal("projects", v.TargetTable);
        Assert.Equal("SELECT_FROM", v.SqlOperation);
    }

    [Fact]
    public void FindCrossSchemaSqlViolations_HandlesInterpolatedStringsSafely()
    {
        const string source = """
            public class Sample
            {
                public string Complex(bool flag, string tenantId) =>
                    $"SELECT id FROM core.projects WHERE note = '{(flag ? new { Text = "FROM core.vendors" }.Text : "ok")}' AND tenant_id = {tenantId}";
            }
            """;

        var violations = FindCrossSchemaSqlViolations("planning", "Sample.cs", source);
        var v = Assert.Single(violations);
        Assert.Equal("core", v.TargetSchema);
        Assert.Equal("projects", v.TargetTable);
        Assert.Equal("SELECT_FROM", v.SqlOperation);
        Assert.Contains("{_}", v.NormalizedFingerprint, StringComparison.Ordinal);
        Assert.Contains("{tenantId}", v.NormalizedFingerprint, StringComparison.Ordinal);
        Assert.DoesNotContain("vendors", v.NormalizedFingerprint, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void FindCrossSchemaSqlViolations_HandlesEscapedCharLiteralsBeforeSqlStrings()
    {
        const string source = """
            public class Sample
            {
                public char[] Separators => ['\'', '\\', '\u0022', '\U00000022', '\x22'];
                public string Q => "SELECT id FROM core.projects";
            }
            """;

        var violations = FindCrossSchemaSqlViolations("planning", "Sample.cs", source);
        var v = Assert.Single(violations);
        Assert.Equal("core", v.TargetSchema);
        Assert.Equal("projects", v.TargetTable);
        Assert.Equal("SELECT_FROM", v.SqlOperation);
    }

    [Fact]
    public void FindCrossSchemaSqlViolations_IgnoresPostgreSqlDollarQuotedAndEscapeStrings()
    {
        const string source = """"
            public class Sample
            {
                public string Q => """
                    SELECT $$FROM core.ignored_dollar$$, $tag$JOIN core.ignored_tag$tag$, E'it\'s FROM core.ignored_escape'
                    FROM core.projects
                    """;
            }
            """";

        var violations = FindCrossSchemaSqlViolations("planning", "Sample.cs", source);
        var v = Assert.Single(violations);
        Assert.Equal("core", v.TargetSchema);
        Assert.Equal("projects", v.TargetTable);
        Assert.Equal("SELECT_FROM", v.SqlOperation);
    }

    [Fact]
    public void FindCrossSchemaSqlViolations_ClassifiesMultiStatementAndNestedSubqueriesAccurately()
    {
        const string source = """
            public class Sample
            {
                public string Multi => "DELETE FROM planning.items; SELECT id FROM core.projects;";
                public string Nested => "DELETE FROM planning.items WHERE project_id IN (SELECT id FROM core.projects)";
            }
            """;

        var violations = FindCrossSchemaSqlViolations("planning", "Sample.cs", source);
        Assert.Equal(2, violations.Count);
        Assert.All(violations, v =>
        {
            Assert.Equal("core", v.TargetSchema);
            Assert.Equal("projects", v.TargetTable);
            Assert.Equal("SELECT_FROM", v.SqlOperation);
        });
    }

    [Theory]
    [InlineData("UPDATE core.projects SET name = 'x'", "UPDATE")]
    [InlineData("DELETE FROM core.projects WHERE id = 1", "DELETE_FROM")]
    [InlineData("INSERT INTO core.projects (id) VALUES (1)", "INSERT_INTO")]
    [InlineData("TRUNCATE core.projects", "TRUNCATE")]
    [InlineData("TRUNCATE TABLE core.projects", "TRUNCATE_TABLE")]
    [InlineData("MERGE INTO core.projects AS target USING src ON target.id = src.id WHEN MATCHED THEN DELETE", "MERGE_INTO")]
    public void FindCrossSchemaSqlViolations_ClassifiesDmlOperationsAccurately(string sql, string expectedOperation)
    {
        var source = "public class Sample { public string Q => \"" + sql + "\"; }";

        var violations = FindCrossSchemaSqlViolations("planning", "Sample.cs", source);
        var v = Assert.Single(violations);
        Assert.Equal("core", v.TargetSchema);
        Assert.Equal("projects", v.TargetTable);
        Assert.Equal(expectedOperation, v.SqlOperation);
    }

    [Fact]
    public void FindCrossSchemaSqlViolations_HandlesCharLiteralQuoteEscapesBeforeSqlStrings()
    {
        const string source = """
            public class Sample
            {
                public char[] Quotes => ['\'', '\\', '\u0027', '\U00000027', '\x27', '\x2'];
                public string Q => "SELECT id FROM core.projects";
            }
            """;

        var violations = FindCrossSchemaSqlViolations("planning", "Sample.cs", source);
        var v = Assert.Single(violations);
        Assert.Equal("core", v.TargetSchema);
        Assert.Equal("projects", v.TargetTable);
        Assert.Equal("SELECT_FROM", v.SqlOperation);
    }

    [Fact]
    public void FindCrossSchemaSqlViolations_HandlesCommentsAndFormatSpecifiersInInterpolationHoles()
    {
        const string source = """
            public class Sample
            {
                public string Q(decimal amount, DateTime date, bool flag) =>
                    $"SELECT id FROM core.projects WHERE amount = {
                        // ignore } and " in line comment
                        amount,10:N2} AND dt = {date:yyyy'-'MM'-'dd} AND tag = {/* } ' " */ flag ? "a:b" : "c"}";
            }
            """;

        var violations = FindCrossSchemaSqlViolations("planning", "Sample.cs", source);
        var v = Assert.Single(violations);
        Assert.Equal("core", v.TargetSchema);
        Assert.Equal("projects", v.TargetTable);
        Assert.Equal("SELECT_FROM", v.SqlOperation);
        Assert.DoesNotContain("line comment", v.NormalizedFingerprint, StringComparison.Ordinal);
        Assert.DoesNotContain("N2", v.NormalizedFingerprint, StringComparison.Ordinal);
        Assert.DoesNotContain("yyyy", v.NormalizedFingerprint, StringComparison.Ordinal);
    }

    [Fact]
    public void FindCrossSchemaSqlViolations_HandlesRawInterpolatedStringsWithMultipleDollarsAndBraces()
    {
        const string source = """""
            public class Sample
            {
                public string TwoDollars(string tenantId, int count) => $$"""
                    SELECT '{"k": {{count}}, "arr": {{{count}}}}' AS meta
                    FROM core.projects
                    WHERE tenant_id = {{tenantId}}
                    """;

                public string ThreeDollars(string projectId) => $$$"""
                    SELECT '{{literal}}' AS note
                    FROM core.work_packages
                    WHERE id = {{{projectId}}}
                    """;
            }
            """"";

        var violations = FindCrossSchemaSqlViolations("planning", "Sample.cs", source);
        Assert.Equal(2, violations.Count);
        Assert.Equal("projects", violations[0].TargetTable);
        Assert.Equal("SELECT_FROM", violations[0].SqlOperation);
        Assert.Contains("{tenantId}", violations[0].NormalizedFingerprint, StringComparison.Ordinal);
        Assert.Equal("work_packages", violations[1].TargetTable);
        Assert.Equal("SELECT_FROM", violations[1].SqlOperation);
        Assert.Contains("{projectId}", violations[1].NormalizedFingerprint, StringComparison.Ordinal);
    }

    [Fact]
    public void FindCrossSchemaSqlViolations_ClassifiesCteSubqueryAndIsolatedStatementsAccurately()
    {
        const string source = """
            public class Sample
            {
                public string CteOuter => "WITH active AS (SELECT id FROM planning.items) SELECT id FROM core.projects";
                public string CteInner => "WITH proj AS (SELECT id FROM core.projects) SELECT id FROM planning.items";
                public string InsertSelect => "INSERT INTO planning.items (id) SELECT id FROM core.projects";
                public string MultiIsolated => "SELECT id FROM planning.items; UPDATE planning.items SET name = 'x' FROM core.projects;";
            }
            """;

        var violations = FindCrossSchemaSqlViolations("planning", "Sample.cs", source);
        Assert.Equal(4, violations.Count);
        Assert.Equal("SELECT_FROM", violations[0].SqlOperation);
        Assert.Equal("SELECT_FROM", violations[1].SqlOperation);
        Assert.Equal("SELECT_FROM", violations[2].SqlOperation);
        Assert.Equal("FROM", violations[3].SqlOperation);
    }

    [Fact]
    public void KnownSqlBaseline_RemainsIndividuallyDetectable()
    {
        var detected = new List<SqlCrossSchemaViolation>();

        foreach (var fileGroup in KnownSqlBaseline.GroupBy(b => b.RelativeFilePath, StringComparer.Ordinal))
        {
            var fullPath = Path.Combine(
                SolutionInventory.RepoRoot,
                fileGroup.Key.Replace('/', Path.DirectorySeparatorChar));
            var moduleName = fileGroup.Key.Split('/')[3].ToLowerInvariant();
            var source = File.ReadAllText(fullPath);

            detected.AddRange(FindCrossSchemaSqlViolations(moduleName, fileGroup.Key, source));
        }

        Assert.Equal(KnownSqlBaseline.Count, detected.Count);
        foreach (var expected in KnownSqlBaseline)
        {
            Assert.Single(detected, v => v == expected);
        }
    }

    internal static List<SqlCrossSchemaViolation> FindCrossSchemaSqlViolations(
        string moduleName,
        string relativePath,
        string source)
    {
        var violations = new List<SqlCrossSchemaViolation>();

        foreach (var literal in ExtractStringLiteralsIgnoringComments(source))
        {
            var searchText = MaskSqlCommentsAndStringLiterals(literal);
            foreach (Match match in SqlSchemaAccessRegex().Matches(searchText))
            {
                var targetSchema = match.Groups["schema"].Value.ToLowerInvariant();
                if (!KnownModuleSchemas.Contains(targetSchema)
                    || string.Equals(targetSchema, moduleName, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                var targetTable = match.Groups["table"].Value.ToLowerInvariant();
                var op = NormalizeOperation(match.Groups["op"].Value, searchText, match.Index);
                var fingerprint = NormalizeWhitespace(literal);

                violations.Add(new SqlCrossSchemaViolation(
                    relativePath,
                    targetSchema,
                    targetTable,
                    op,
                    fingerprint));
            }
        }

        return violations;
    }

    private static bool IsBuildArtifactPath(string path) =>
        path.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.OrdinalIgnoreCase)
        || path.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.OrdinalIgnoreCase);

    private static string NormalizeOperation(string rawOp, string searchText, int matchIndex)
    {
        var collapsed = NormalizeWhitespace(rawOp).ToUpperInvariant();
        if (collapsed == "FROM")
        {
            var statementSlice = GetCurrentStatementOrSubquerySlice(searchText, matchIndex).TrimStart();
            if (StartsWithSqlKeyword(statementSlice, "DELETE"))
            {
                return "DELETE_FROM";
            }

            if (StartsWithSqlKeyword(statementSlice, "SELECT")
                || StartsWithSqlKeyword(statementSlice, "WITH"))
            {
                return "SELECT_FROM";
            }

            // Handles statements such as: INSERT INTO local_table SELECT ... FROM other_schema.table
            if (SelectKeywordRegex().IsMatch(statementSlice))
            {
                return "SELECT_FROM";
            }

            return "FROM";
        }

        if (collapsed.StartsWith("INSERT", StringComparison.Ordinal))
        {
            return "INSERT_INTO";
        }

        if (collapsed.StartsWith("DELETE", StringComparison.Ordinal))
        {
            return "DELETE_FROM";
        }

        if (collapsed.StartsWith("MERGE", StringComparison.Ordinal))
        {
            return "MERGE_INTO";
        }

        return collapsed.Replace(' ', '_');
    }

    private static string GetCurrentStatementOrSubquerySlice(string sql, int matchIndex)
    {
        var stack = new Stack<int>();
        stack.Push(0);

        for (var i = 0; i < matchIndex; i++)
        {
            var c = sql[i];
            if (c == ';')
            {
                stack.Clear();
                stack.Push(i + 1);
            }
            else if (c == '(')
            {
                stack.Push(i + 1);
            }
            else if (c == ')' && stack.Count > 1)
            {
                stack.Pop();
            }
        }

        var start = stack.Peek();
        return start < matchIndex ? sql[start..matchIndex] : string.Empty;
    }

    private static bool StartsWithSqlKeyword(string slice, string keyword) =>
        slice.StartsWith(keyword, StringComparison.OrdinalIgnoreCase)
        && (slice.Length == keyword.Length || !char.IsLetterOrDigit(slice[keyword.Length]));

    private static string NormalizeWhitespace(string input) =>
        WhitespaceRegex().Replace(input.Trim(), " ");

    /// <summary>
    /// Masks SQL comments (-- and /* ... */), single-quoted string literals ('...'),
    /// PostgreSQL escape string literals (E'...'), and PostgreSQL dollar-quoted strings
    /// ($$...$$ and $tag$...$tag$) with spaces on a search copy while keeping character
    /// positions aligned and leaving the original normalized SQL literal intact for fingerprinting.
    /// </summary>
    private static string MaskSqlCommentsAndStringLiterals(string sql)
    {
        var chars = sql.ToCharArray();
        var i = 0;
        var len = chars.Length;

        while (i < len)
        {
            // SQL line comment (-- ...)
            if (chars[i] == '-' && i + 1 < len && chars[i + 1] == '-')
            {
                chars[i] = ' ';
                chars[i + 1] = ' ';
                i += 2;
                while (i < len && chars[i] != '\n')
                {
                    if (chars[i] != '\r')
                    {
                        chars[i] = ' ';
                    }
                    i++;
                }
                continue;
            }

            // SQL block comment (/* ... */)
            if (chars[i] == '/' && i + 1 < len && chars[i + 1] == '*')
            {
                chars[i] = ' ';
                chars[i + 1] = ' ';
                i += 2;
                while (i + 1 < len && !(chars[i] == '*' && chars[i + 1] == '/'))
                {
                    if (chars[i] != '\n' && chars[i] != '\r')
                    {
                        chars[i] = ' ';
                    }
                    i++;
                }
                if (i + 1 < len)
                {
                    chars[i] = ' ';
                    chars[i + 1] = ' ';
                    i += 2;
                }
                continue;
            }

            // PostgreSQL dollar-quoted string ($$...$$ or $tag$...$tag$)
            if (chars[i] == '$' && TryMatchDollarTag(sql, i, out var dollarTag))
            {
                for (var t = 0; t < dollarTag.Length; t++)
                {
                    chars[i + t] = ' ';
                }
                i += dollarTag.Length;

                var closeIdx = sql.IndexOf(dollarTag, i, StringComparison.Ordinal);
                var end = closeIdx >= 0 ? closeIdx + dollarTag.Length : len;
                while (i < end)
                {
                    if (chars[i] != '\n' && chars[i] != '\r')
                    {
                        chars[i] = ' ';
                    }
                    i++;
                }
                continue;
            }

            // PostgreSQL escape string literal (E'...' / e'...')
            if ((chars[i] == 'E' || chars[i] == 'e')
                && i + 1 < len
                && chars[i + 1] == '\''
                && (i == 0 || (!char.IsLetterOrDigit(chars[i - 1]) && chars[i - 1] != '_')))
            {
                chars[i] = ' ';
                i += 2; // skip E and opening '
                while (i < len)
                {
                    if (chars[i] == '\\' && i + 1 < len)
                    {
                        if (chars[i] != '\n' && chars[i] != '\r') chars[i] = ' ';
                        if (chars[i + 1] != '\n' && chars[i + 1] != '\r') chars[i + 1] = ' ';
                        i += 2;
                        continue;
                    }

                    if (chars[i] == '\'')
                    {
                        if (i + 1 < len && chars[i + 1] == '\'')
                        {
                            chars[i] = ' ';
                            chars[i + 1] = ' ';
                            i += 2;
                            continue;
                        }
                        i++;
                        break;
                    }

                    if (chars[i] != '\n' && chars[i] != '\r')
                    {
                        chars[i] = ' ';
                    }
                    i++;
                }
                continue;
            }

            // SQL single-quoted string literal ('...' with '' escape)
            if (chars[i] == '\'')
            {
                i++;
                while (i < len)
                {
                    if (chars[i] == '\'')
                    {
                        if (i + 1 < len && chars[i + 1] == '\'')
                        {
                            chars[i] = ' ';
                            chars[i + 1] = ' ';
                            i += 2;
                            continue;
                        }
                        i++;
                        break;
                    }

                    if (chars[i] != '\n' && chars[i] != '\r')
                    {
                        chars[i] = ' ';
                    }
                    i++;
                }
                continue;
            }

            i++;
        }

        return new string(chars);
    }

    private static bool TryMatchDollarTag(string sql, int index, out string tag)
    {
        tag = string.Empty;
        var len = sql.Length;
        if (index >= len || sql[index] != '$')
        {
            return false;
        }

        var j = index + 1;
        if (j < len && sql[j] == '$')
        {
            tag = "$$";
            return true;
        }

        if (j < len && (char.IsLetter(sql[j]) || sql[j] == '_'))
        {
            j++;
            while (j < len && (char.IsLetterOrDigit(sql[j]) || sql[j] == '_'))
            {
                j++;
            }

            if (j < len && sql[j] == '$')
            {
                tag = sql[index..(j + 1)];
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Extracts C# string literals (regular, verbatim, interpolated, raw, and '+'-concatenated
    /// adjacent compile-time literals) while skipping C# comments and character literals.
    /// </summary>
    private static List<string> ExtractStringLiteralsIgnoringComments(string source)
    {
        var results = new List<string>();
        var i = 0;
        var len = source.Length;

        while (i < len)
        {
            i = SkipCommentsAndWhitespace(source, i, skipWhitespace: false);
            if (i >= len)
            {
                break;
            }

            // C# character literal ('x', '\'', '\\', '\u0022', '\U00000022', '\x22', etc.)
            if (source[i] == '\'')
            {
                i = SkipCharLiteral(source, i);
                continue;
            }

            if (TryReadSingleStringLiteral(source, i, out var text, out var nextIndex))
            {
                var combined = new StringBuilder(text);
                i = nextIndex;

                // Coalesce adjacent compile-time '+'-concatenated string literals.
                while (true)
                {
                    var afterWs = SkipCommentsAndWhitespace(source, i, skipWhitespace: true);
                    if (afterWs >= len || source[afterWs] != '+')
                    {
                        break;
                    }

                    var afterPlus = SkipCommentsAndWhitespace(source, afterWs + 1, skipWhitespace: true);
                    if (!TryReadSingleStringLiteral(source, afterPlus, out var nextText, out var afterNext))
                    {
                        break;
                    }

                    combined.Append(nextText);
                    i = afterNext;
                }

                results.Add(combined.ToString());
                continue;
            }

            i++;
        }

        return results;
    }

    private static int SkipCommentsAndWhitespace(string source, int index, bool skipWhitespace)
    {
        var i = index;
        var len = source.Length;

        while (i < len)
        {
            if (skipWhitespace && char.IsWhiteSpace(source[i]))
            {
                i++;
                continue;
            }

            if (source[i] == '/' && i + 1 < len && source[i + 1] == '/')
            {
                i += 2;
                while (i < len && source[i] != '\n')
                {
                    i++;
                }
                continue;
            }

            if (source[i] == '/' && i + 1 < len && source[i + 1] == '*')
            {
                i += 2;
                while (i + 1 < len && !(source[i] == '*' && source[i + 1] == '/'))
                {
                    i++;
                }
                i = i + 1 < len ? i + 2 : len;
                continue;
            }

            break;
        }

        return i;
    }

    private static int SkipCharLiteral(string source, int index)
    {
        var len = source.Length;
        var i = index + 1;
        if (i >= len)
        {
            return index + 1;
        }

        if (source[i] == '\\')
        {
            i++;
            if (i >= len)
            {
                return index + 1;
            }

            switch (source[i])
            {
                case 'u':
                    i++;
                    for (var d = 0; d < 4; d++)
                    {
                        if (i >= len || !IsHexDigit(source[i]))
                        {
                            return index + 1;
                        }
                        i++;
                    }
                    break;
                case 'U':
                    i++;
                    for (var d = 0; d < 8; d++)
                    {
                        if (i >= len || !IsHexDigit(source[i]))
                        {
                            return index + 1;
                        }
                        i++;
                    }
                    break;
                case 'x':
                    i++;
                    var hexCount = 0;
                    while (hexCount < 4 && i < len && IsHexDigit(source[i]))
                    {
                        i++;
                        hexCount++;
                    }
                    if (hexCount == 0)
                    {
                        return index + 1;
                    }
                    break;
                default:
                    // Simple escape: \', \\, \", \0, \a, \b, \f, \n, \r, \t, \v
                    i++;
                    break;
            }
        }
        else if (source[i] != '\'' && source[i] != '\n' && source[i] != '\r')
        {
            i++;
        }
        else
        {
            return index + 1;
        }

        return i < len && source[i] == '\'' ? i + 1 : index + 1;
    }

    private static bool IsHexDigit(char c) =>
        (c >= '0' && c <= '9')
        || (c >= 'a' && c <= 'f')
        || (c >= 'A' && c <= 'F');

    private static bool TryReadSingleStringLiteral(
        string source,
        int index,
        out string value,
        out int nextIndex)
    {
        value = string.Empty;
        nextIndex = index;
        var len = source.Length;
        if (index >= len)
        {
            return false;
        }

        var c = source[index];

        // Raw string literal ($*""" ... """)
        if (c == '$' || c == '"')
        {
            var dollarCount = 0;
            while (index + dollarCount < len && source[index + dollarCount] == '$')
            {
                dollarCount++;
            }

            var j = index + dollarCount;
            if (j + 2 < len && source[j] == '"' && source[j + 1] == '"' && source[j + 2] == '"')
            {
                var quoteCount = 0;
                while (j + quoteCount < len && source[j + quoteCount] == '"')
                {
                    quoteCount++;
                }

                var start = j + quoteCount;
                if (dollarCount == 0)
                {
                    var closing = new string('"', quoteCount);
                    var end = source.IndexOf(closing, start, StringComparison.Ordinal);
                    if (end >= 0)
                    {
                        value = source[start..end];
                        nextIndex = end + quoteCount;
                        return true;
                    }
                }
                else
                {
                    var sb = new StringBuilder();
                    var k = start;
                    while (k < len)
                    {
                        if (HasConsecutiveChar(source, k, '"', quoteCount))
                        {
                            value = sb.ToString();
                            nextIndex = k + quoteCount;
                            return true;
                        }

                        if (source[k] == '{' && HasConsecutiveChar(source, k, '{', dollarCount))
                        {
                            var braceRun = CountConsecutiveChar(source, k, '{');
                            var literalCount = braceRun - dollarCount;
                            if (literalCount > 0)
                            {
                                sb.Append('{', literalCount);
                            }

                            var holeStart = k + braceRun;
                            if (!TryReadInterpolationHole(source, holeStart, dollarCount, out var placeholder, out var afterHole))
                            {
                                return false;
                            }

                            sb.Append(placeholder);
                            k = afterHole;
                            continue;
                        }

                        sb.Append(source[k]);
                        k++;
                    }
                }
            }
        }

        // Verbatim or interpolated verbatim (@"...", $@"...", @$"...")
        if ((c == '@' && index + 1 < len && source[index + 1] == '"')
            || (c == '$' && index + 2 < len && source[index + 1] == '@' && source[index + 2] == '"')
            || (c == '@' && index + 2 < len && source[index + 1] == '$' && source[index + 2] == '"'))
        {
            var isInterpolated = c == '$' || (index + 1 < len && source[index + 1] == '$');
            var start = source.IndexOf('"', index) + 1;
            var sb = new StringBuilder();
            var k = start;
            while (k < len)
            {
                if (source[k] == '"')
                {
                    if (k + 1 < len && source[k + 1] == '"')
                    {
                        sb.Append('"');
                        k += 2;
                        continue;
                    }
                    k++;
                    break;
                }

                if (isInterpolated && source[k] == '{')
                {
                    if (k + 1 < len && source[k + 1] == '{')
                    {
                        sb.Append('{');
                        k += 2;
                        continue;
                    }

                    if (!TryReadInterpolationHole(source, k + 1, 1, out var placeholder, out var afterHole))
                    {
                        return false;
                    }

                    sb.Append(placeholder);
                    k = afterHole;
                    continue;
                }

                if (isInterpolated && source[k] == '}' && k + 1 < len && source[k + 1] == '}')
                {
                    sb.Append('}');
                    k += 2;
                    continue;
                }

                sb.Append(source[k]);
                k++;
            }

            value = sb.ToString();
            nextIndex = k;
            return true;
        }

        // Regular or interpolated string ("..." or $"...")
        if (c == '"' || (c == '$' && index + 1 < len && source[index + 1] == '"'))
        {
            var isInterpolated = c == '$';
            var start = isInterpolated ? index + 2 : index + 1;
            var sb = new StringBuilder();
            var k = start;
            while (k < len)
            {
                if (source[k] == '\\' && k + 1 < len)
                {
                    var esc = source[k + 1];
                    sb.Append(esc switch
                    {
                        'n' => '\n',
                        'r' => '\r',
                        't' => '\t',
                        '"' => '"',
                        '\\' => '\\',
                        _ => esc
                    });
                    k += 2;
                    continue;
                }

                if (source[k] == '"')
                {
                    k++;
                    break;
                }

                if (isInterpolated && source[k] == '{')
                {
                    if (k + 1 < len && source[k + 1] == '{')
                    {
                        sb.Append('{');
                        k += 2;
                        continue;
                    }

                    if (!TryReadInterpolationHole(source, k + 1, 1, out var placeholder, out var afterHole))
                    {
                        return false;
                    }

                    sb.Append(placeholder);
                    k = afterHole;
                    continue;
                }

                if (isInterpolated && source[k] == '}' && k + 1 < len && source[k + 1] == '}')
                {
                    sb.Append('}');
                    k += 2;
                    continue;
                }

                sb.Append(source[k]);
                k++;
            }

            value = sb.ToString();
            nextIndex = k;
            return true;
        }

        return false;
    }

    private static bool TryReadInterpolationHole(
        string source,
        int startIndex,
        int closingBraceCount,
        out string placeholder,
        out int afterHole)
    {
        placeholder = "{_}";
        afterHole = startIndex;
        var len = source.Length;
        var i = startIndex;
        var nestedBraces = 0;
        var ternaryDepth = 0;
        var inFormatSpecifier = false;
        var hasComplexToken = false;

        while (i < len)
        {
            if (inFormatSpecifier)
            {
                if (source[i] == '}' && HasConsecutiveChar(source, i, '}', closingBraceCount))
                {
                    placeholder = "{_}";
                    afterHole = i + closingBraceCount;
                    return true;
                }

                i++;
                continue;
            }

            if (source[i] == '/' && i + 1 < len && source[i + 1] == '/')
            {
                hasComplexToken = true;
                i += 2;
                while (i < len && source[i] != '\n')
                {
                    i++;
                }
                continue;
            }

            if (source[i] == '/' && i + 1 < len && source[i + 1] == '*')
            {
                hasComplexToken = true;
                i += 2;
                while (i + 1 < len && !(source[i] == '*' && source[i + 1] == '/'))
                {
                    i++;
                }
                if (i + 1 >= len)
                {
                    return false;
                }
                i += 2;
                continue;
            }

            if (source[i] == '\'')
            {
                hasComplexToken = true;
                i = SkipCharLiteral(source, i);
                continue;
            }

            if (TryReadSingleStringLiteral(source, i, out _, out var afterNestedString))
            {
                hasComplexToken = true;
                i = afterNestedString;
                continue;
            }

            if (source[i] == '?')
            {
                hasComplexToken = true;
                if (i + 1 < len && (source[i + 1] == '?' || source[i + 1] == '.'))
                {
                    i += 2;
                    continue;
                }

                if (nestedBraces == 0)
                {
                    ternaryDepth++;
                }
                i++;
                continue;
            }

            if (source[i] == ':')
            {
                hasComplexToken = true;
                if (i + 1 < len && source[i + 1] == ':')
                {
                    i += 2;
                    continue;
                }

                if (nestedBraces == 0)
                {
                    if (ternaryDepth > 0)
                    {
                        ternaryDepth--;
                    }
                    else
                    {
                        inFormatSpecifier = true;
                    }
                }
                i++;
                continue;
            }

            if (source[i] == '{')
            {
                hasComplexToken = true;
                nestedBraces++;
                i++;
                continue;
            }

            if (source[i] == '}')
            {
                if (nestedBraces > 0)
                {
                    nestedBraces--;
                    i++;
                    continue;
                }

                if (HasConsecutiveChar(source, i, '}', closingBraceCount))
                {
                    var expr = source[startIndex..i];
                    placeholder = !hasComplexToken && SimpleInterpolationExprRegex().IsMatch(expr)
                        ? $"{{{expr}}}"
                        : "{_}";
                    afterHole = i + closingBraceCount;
                    return true;
                }
            }

            i++;
        }

        return false;
    }

    private static bool HasConsecutiveChar(string source, int index, char expected, int count)
    {
        if (index + count > source.Length)
        {
            return false;
        }

        for (var i = 0; i < count; i++)
        {
            if (source[index + i] != expected)
            {
                return false;
            }
        }

        return true;
    }

    private static int CountConsecutiveChar(string source, int index, char expected)
    {
        var count = 0;
        while (index + count < source.Length && source[index + count] == expected)
        {
            count++;
        }

        return count;
    }

    [GeneratedRegex(
        @"(?<op>\b(?:FROM|JOIN|INSERT\s+INTO|UPDATE|DELETE\s+FROM|MERGE\s+INTO|TRUNCATE(?:\s+TABLE)?)\b)\s+(?:""(?<schema>[a-zA-Z_][a-zA-Z0-9_]*)""|(?<schema>[a-zA-Z_][a-zA-Z0-9_]*))\s*\.\s*(?:""(?<table>[a-zA-Z_][a-zA-Z0-9_]*)""|(?<table>[a-zA-Z_][a-zA-Z0-9_]*))",
        RegexOptions.IgnoreCase | RegexOptions.Compiled)]
    private static partial Regex SqlSchemaAccessRegex();

    [GeneratedRegex(@"\bSELECT\b", RegexOptions.IgnoreCase | RegexOptions.Compiled)]
    private static partial Regex SelectKeywordRegex();

    [GeneratedRegex(@"^[a-zA-Z_][a-zA-Z0-9_.]*$", RegexOptions.Compiled)]
    private static partial Regex SimpleInterpolationExprRegex();

    [GeneratedRegex(@"\s+", RegexOptions.Compiled)]
    private static partial Regex WhitespaceRegex();

    private sealed class StubTenantContext : ITenantContext
    {
        public bool HasTenant => false;
        public TenantId Current => throw new InvalidOperationException("No tenant in design-time check.");
    }
}

