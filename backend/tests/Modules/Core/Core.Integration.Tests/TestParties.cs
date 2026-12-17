using Construction.Core.Core.Domain.Parties;
using Construction.Kernel.Tenancy;

namespace Construction.Core.Integration.Tests;

/// <summary>
/// core.projects.client_party_id and consultant_party_id are foreign keys to core.parties, so a test that
/// stores a project with a client must store that party first.
/// </summary>
internal static class TestParties
{
    public static Party New(TenantId tenant, string? name = null)
    {
        var id = Guid.CreateVersion7();
        name ??= $"Test Party {id:N}";
        var party = Party.Create(
            id, tenant, $"PTY-{Guid.NewGuid():N}"[..16], PartyKind.Company,
            normalizedName: name.ToLowerInvariant(), countryCode: "EG",
            requiresReview: false, nameEn: name);
        party.Roles.Add(PartyRole.Create(Guid.CreateVersion7(), tenant, id, PartyRoleType.Client, qualificationEnabled: false));
        return party;
    }
}
