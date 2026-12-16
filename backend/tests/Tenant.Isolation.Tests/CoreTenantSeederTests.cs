using Construction.Tenant.Isolation.Tests.Seed;
using Npgsql;
using Xunit;

namespace Construction.Tenant.Isolation.Tests;

[Collection(TenantIsolationTestGroup.Name)]
public sealed class CoreTenantSeederTests(TenantIsolationFixture fixture)
{
    [TenantIsolationFact]
    public async Task EnsurePartyDuplicateCandidate_WhenCandidateAlreadyExists_ReturnsExistingIdWithoutMutatingStatus()
    {
        var tenantId = Guid.NewGuid();
        var rawFirst = Guid.NewGuid();
        var rawSecond = Guid.NewGuid();
        var (partyAId, partyBId) = rawFirst.CompareTo(rawSecond) < 0
            ? (rawFirst, rawSecond)
            : (rawSecond, rawFirst);
        var existingId = Guid.NewGuid();

        await using var adminConn = await fixture.OpenAdminConnectionAsync();
        await using var tx = await adminConn.BeginTransactionAsync();

        // Pre-seed an existing candidate with a non-open status and distinct score.
        await using (var seedCmd = new NpgsqlCommand(
            """
            INSERT INTO core.party_duplicate_candidates
                (id, tenant_id, party_a_id, party_b_id, match_type, score, status)
            VALUES
                (@id, @tid, @partyA, @partyB, 'name_similar', 0.92, 'dismissed');
            """,
            adminConn,
            tx))
        {
            seedCmd.Parameters.AddWithValue("id", existingId);
            seedCmd.Parameters.AddWithValue("tid", tenantId);
            seedCmd.Parameters.AddWithValue("partyA", partyAId);
            seedCmd.Parameters.AddWithValue("partyB", partyBId);
            Assert.Equal(1, await seedCmd.ExecuteNonQueryAsync());
        }

        // Invoke seeder helper with reversed party order and explicit transaction enlistment.
        var returnedId = await CoreTenantSeeder.EnsurePartyDuplicateCandidateAsync(
            adminConn,
            tenantId,
            partyBId,
            partyAId,
            transaction: tx);

        Assert.Equal(existingId, returnedId);

        // Verify normalized pair did not create a duplicate record and existing business state was not mutated.
        await using (var countCmd = new NpgsqlCommand(
            """
            SELECT COUNT(*)
            FROM core.party_duplicate_candidates
            WHERE tenant_id = @tid
              AND party_a_id = @partyA
              AND party_b_id = @partyB
              AND match_type = 'name_similar';
            """,
            adminConn,
            tx))
        {
            countCmd.Parameters.AddWithValue("tid", tenantId);
            countCmd.Parameters.AddWithValue("partyA", partyAId);
            countCmd.Parameters.AddWithValue("partyB", partyBId);
            Assert.Equal(1L, (long)(await countCmd.ExecuteScalarAsync())!);
        }

        await using (var verifyCmd = new NpgsqlCommand(
            """
            SELECT status, score
            FROM core.party_duplicate_candidates
            WHERE tenant_id = @tid AND id = @id;
            """,
            adminConn,
            tx))
        {
            verifyCmd.Parameters.AddWithValue("tid", tenantId);
            verifyCmd.Parameters.AddWithValue("id", existingId);

            await using var reader = await verifyCmd.ExecuteReaderAsync();
            Assert.True(await reader.ReadAsync());
            Assert.Equal("dismissed", reader.GetString(0));
            Assert.Equal(0.92m, reader.GetDecimal(1));
        }

        await tx.RollbackAsync();
    }
}
