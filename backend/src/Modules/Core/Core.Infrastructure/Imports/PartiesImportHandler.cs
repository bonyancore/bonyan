using System.Data.Common;
using Construction.Core.Contracts;
using Construction.Core.Contracts.Events;
using Construction.Core.Core.Domain.Parties;
using Construction.Core.Infrastructure.Application;
using Construction.Core.Infrastructure.Persistence;
using Construction.Kernel;
using Construction.Kernel.Tenancy;
using Construction.Persistence;
using Construction.Platform.Contracts;
using Construction.Platform.Core.Application.Imports;
using Construction.Platform.Core.Domain.Imports;
using Microsoft.EntityFrameworkCore;

namespace Construction.Core.Infrastructure.Imports;

/// <summary>
/// <c>core.parties</c> import type: suppliers, subcontractors, clients and the other parties. One row is one
/// party with at most one contact. Bank accounts are never imported: they need verification by a second person.
/// </summary>
internal sealed class PartiesImportHandler(
    CoreDbContext db,
    ITenantContext tenant,
    ICorePlatformGateway platform,
    IClock clock,
    bool requiresReview) : CoreImportHandler(db, tenant, clock)
{
    private static readonly ImportColumn[] ColumnSet =
    [
        new("partyKind", "نوع الطرف", "Party kind", ImportColumnType.Text, Required: true, Example: "company"),
        new("countryCode", "كود الدولة", "Country code", ImportColumnType.Text, Required: true, Example: "EG"),
        new("nameAr", "الاسم بالعربية", "Arabic name", ImportColumnType.Text),
        new("nameEn", "الاسم بالإنجليزية", "English name", ImportColumnType.Text),
        new("roles", "الأدوار", "Roles", ImportColumnType.Text, Example: "supplier,subcontractor"),
        new("taxNo", "رقم التسجيل الضريبي", "Tax registration no", ImportColumnType.Text),
        new("commercialRegNo", "رقم السجل التجاري", "Commercial register no", ImportColumnType.Text),
        new("city", "المدينة", "City", ImportColumnType.Text),
        new("governorate", "المحافظة", "Governorate", ImportColumnType.Text),
        new("address", "العنوان", "Address", ImportColumnType.Text),
        new("paymentTermsDays", "أيام السداد", "Payment terms (days)", ImportColumnType.WholeNumber),
        new("contactName", "اسم جهة الاتصال", "Contact name", ImportColumnType.Text),
        new("contactPhone", "هاتف جهة الاتصال", "Contact phone", ImportColumnType.Text),
        new("contactEmail", "بريد جهة الاتصال", "Contact email", ImportColumnType.Text)
    ];

    private static readonly (string Column, IdentifierType Type)[] IdentifierColumns =
    [
        ("taxNo", IdentifierType.TaxRegistration),
        ("commercialRegNo", IdentifierType.CommercialRegister)
    ];

    public override string Code => "core.parties";

    public override string PermissionCode => CorePermissions.PartyImport;

    public override string NameAr => "الموردين والأطراف";

    public override string NameEn => "Suppliers and parties";

    public override IReadOnlyList<ImportColumn> Columns => ColumnSet;

    protected override async Task ValidateRowsAsync(
        CoreDbContext context,
        IReadOnlyList<ImportRowInput> rows,
        List<ImportValidationIssue> issues,
        CancellationToken ct)
    {
        var taken = (await context.PartyIdentifiers.AsNoTracking()
                .Select(i => new { i.IdType, i.NormalizedValue })
                .ToListAsync(ct).ConfigureAwait(false))
            .Select(i => (i.IdType, i.NormalizedValue))
            .ToHashSet();
        var similar = await SimilarNamesAsync(context, rows, ct).ConfigureAwait(false);
        var seenNames = new HashSet<string>(StringComparer.Ordinal);

        foreach (var row in rows)
        {
            void Error(string column, string code) =>
                issues.Add(new ImportValidationIssue(row.RowNo, column, code));

            if (!TryParseKind(Text(row, "partyKind"), out _)) Error("partyKind", CoreErrorCodes.PartyTypeInvalid);
            if (Text(row, "countryCode") is null) Error("countryCode", PartyCountryRequired);

            var name = NormalizedName(row);
            if (name is null) Error("nameAr", CoreErrorCodes.PartyNameRequired);

            if (!TryParseRoles(Text(row, "roles"), out _)) Error("roles", PartyRoleInvalid);

            foreach (var (column, type) in IdentifierColumns)
            {
                if (Text(row, column) is not { } value) continue;
                var normalized = PartyNormalization.Identifier(type, value);
                if (normalized.Length == 0) Error(column, PartyIdentifierInvalid);
                else if (!taken.Add((type, normalized))) Error(column, PartyDuplicateIdentifier);
            }

            if (Number(row, "paymentTermsDays") < 0) Error("paymentTermsDays", PartyPaymentTermsInvalid);

            if (Text(row, "contactName") is null
                && (Text(row, "contactPhone") is not null || Text(row, "contactEmail") is not null))
                Error("contactName", PartyContactNameRequired);

            // A similar name is only a warning: two real companies can be called almost the same.
            if (name is not null && (!seenNames.Add(name) || similar.Contains(name)))
            {
                issues.Add(new ImportValidationIssue(
                    row.RowNo, "nameAr", CoreErrorCodes.PartyDuplicateWarning, ImportSeverity.Warning));
            }
        }
    }

    protected override async Task<IReadOnlyList<Guid>> WriteRowsAsync(
        CoreDbContext context,
        EfOutboxWriter outbox,
        IReadOnlyList<ImportRowInput> rows,
        ImportContext import,
        DbConnection connection,
        DbTransaction transaction,
        CancellationToken ct)
    {
        var tenantId = import.TenantId;
        var ids = new List<Guid>(rows.Count);
        foreach (var row in rows)
        {
            if (!TryParseKind(Text(row, "partyKind"), out var kind))
                throw new InvalidOperationException(CoreErrorCodes.PartyTypeInvalid);
            if (!TryParseRoles(Text(row, "roles"), out var roles))
                throw new InvalidOperationException(PartyRoleInvalid);

            var id = Guid.CreateVersion7();
            var partyNo = await platform.AllocatePartyNumberAsync(connection, transaction, id, ct).ConfigureAwait(false);
            var party = Party.Create(
                id, tenantId, partyNo, kind, NormalizedName(row)!, Text(row, "countryCode")!.ToUpperInvariant(),
                requiresReview, Text(row, "nameAr"), Text(row, "nameEn"), city: Text(row, "city"),
                governorate: Text(row, "governorate"), address: Text(row, "address"),
                paymentTermsDays: (int?)Number(row, "paymentTermsDays"));
            party.MarkImported();

            foreach (var role in roles)
                party.Roles.Add(PartyRole.Create(Guid.CreateVersion7(), tenantId, id, role, qualificationEnabled: true));

            foreach (var (column, type) in IdentifierColumns)
            {
                if (Text(row, column) is not { } value) continue;
                party.Identifiers.Add(PartyIdentifier.Create(
                    Guid.CreateVersion7(), tenantId, id, type, value, PartyNormalization.Identifier(type, value)));
            }

            if (Text(row, "contactName") is { } contact)
            {
                party.Contacts.Add(PartyContact.Create(
                    Guid.CreateVersion7(), tenantId, id, contact, ContactType.Commercial, true,
                    email: Text(row, "contactEmail"), phone: Text(row, "contactPhone")));
            }

            context.Parties.Add(party);
            outbox.Publish(new PartyCreatedV1(
                party.Id, party.PartyNo, party.NameAr, party.NameEn, party.PartyKind.ToDbValue(),
                party.Status.ToDbValue(), roles.Select(r => r.ToDbValue()).ToArray()),
                actorId: import.ActorId);
            ids.Add(id);
        }

        return ids;
    }

    // BR-COR-25: record likely duplicates for review, once per chunk rather than once per party.
    protected override async Task AfterSaveAsync(CoreDbContext context, CancellationToken ct)
    {
        var scan = await new PartyDuplicateService(context, Tenant).ScanAsync(ct).ConfigureAwait(false);
        if (scan.IsFailure) throw new InvalidOperationException(scan.Error.Code);
    }

    private const string PartyCountryRequired = "core.party_country_required";
    private const string PartyRoleInvalid = "core.party_role_invalid";
    private const string PartyIdentifierInvalid = "core.party_identifier_invalid";
    private const string PartyDuplicateIdentifier = "core.party_duplicate_identifier";
    private const string PartyPaymentTermsInvalid = "core.party_payment_terms_invalid";
    private const string PartyContactNameRequired = "core.party_contact_name_required";

    private static string? NormalizedName(ImportRowInput row)
    {
        var name = Text(row, "nameAr") ?? Text(row, "nameEn");
        if (name is null) return null;
        var normalized = PartyNormalization.Name(name);
        return normalized.Length == 0 ? name.ToLowerInvariant() : normalized;
    }

    private static bool TryParseKind(string? raw, out PartyKind kind)
    {
        kind = default;
        if (raw is null) return false;
        try
        {
            kind = PartyEnumExtensions.ParsePartyKind(raw.ToLowerInvariant());
            return true;
        }
        catch (ArgumentOutOfRangeException)
        {
            return false;
        }
    }

    // A list in one cell, separated by a comma (Latin or Arabic) or a semicolon.
    private static bool TryParseRoles(string? raw, out List<PartyRoleType> roles)
    {
        roles = [];
        if (raw is null) return true;
        foreach (var part in raw.Split([',', '،', ';'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            try
            {
                var role = PartyEnumExtensions.ParsePartyRole(part.ToLowerInvariant());
                if (!roles.Contains(role)) roles.Add(role);
            }
            catch (ArgumentOutOfRangeException)
            {
                return false;
            }
        }

        return true;
    }

    // One set-based query for the whole file, with the same trigram threshold as duplicate detection.
    private async Task<HashSet<string>> SimilarNamesAsync(
        CoreDbContext context, IReadOnlyList<ImportRowInput> rows, CancellationToken ct)
    {
        var names = rows.Select(NormalizedName).OfType<string>().Distinct(StringComparer.Ordinal).ToArray();
        if (names.Length == 0) return [];

        var tenantId = Tenant.Current.Value;
        var matches = await context.Database.SqlQueryRaw<string>("""
            SELECT n.name AS "Value"
            FROM unnest({0}) AS n(name)
            WHERE EXISTS (
                SELECT 1 FROM core.parties p
                WHERE p.tenant_id = {1} AND p.status <> 'merged' AND similarity(p.normalized_name, n.name) >= 0.75)
            """, names, tenantId)
            .ToListAsync(ct).ConfigureAwait(false);
        return matches.ToHashSet(StringComparer.Ordinal);
    }
}
