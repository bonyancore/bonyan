using Construction.Kernel.Tenancy;
using Construction.Procurement.Core.Domain.Suppliers;
using Xunit;

namespace Construction.Procurement.Domain.Tests;

public sealed class SupplierProfileTests
{
    [Fact]
    public void CoreNewOrdersBlockPlacesApprovedSupplierOnHoldAndUnblockRestoresApproval()
    {
        var profile = CreateProfile();
        profile.Approve();

        profile.ApplyCoreBlock("new_orders", "documents_expired", DateTimeOffset.UtcNow, Guid.NewGuid());

        Assert.Equal(SupplierProfileStatus.OnHold, profile.Status);
        Assert.Equal("blocked", profile.CoreStatus);

        profile.ApplyCoreUnblock("active");

        Assert.Equal(SupplierProfileStatus.Approved, profile.Status);
        Assert.Equal("active", profile.CoreStatus);
        Assert.Null(profile.BlockedAt);
    }

    [Fact]
    public void CoreAllBlockPreventsApprovalAndUnblockRestoresCandidateStatus()
    {
        var profile = CreateProfile();

        profile.ApplyCoreBlock("all", "legal", DateTimeOffset.UtcNow, null);

        Assert.Equal(SupplierProfileStatus.Blocked, profile.Status);
        Assert.Throws<Construction.Kernel.DomainRuleViolation>(profile.Approve);

        profile.ApplyCoreUnblock("active");

        Assert.Equal(SupplierProfileStatus.Candidate, profile.Status);
    }

    [Fact]
    public void CoreBlockEventDoesNotOverwriteReasonReturnedByStatusCommand()
    {
        var profile = CreateProfile();

        profile.ApplyCoreBlock("new_orders", "documents_expired", DateTimeOffset.UtcNow, null,
            "The tax document expired.");
        profile.ApplyCoreBlock("new_orders", "documents_expired", DateTimeOffset.UtcNow, null);

        Assert.Equal("The tax document expired.", profile.StatusReason);
    }

    [Fact]
    public void ProfileUpdatesRejectNegativeCreditOrLeadTimes()
    {
        var profile = CreateProfile();

        Assert.Throws<Construction.Kernel.DomainRuleViolation>(() => profile.UpdateProfile(
            paymentTermsCode: null,
            creditDays: -1,
            creditLimitAmount: null,
            deliversToSites: null,
            leadTimeDaysTypical: null,
            taxRegistrationCheckedOn: null,
            notes: null));
    }

    private static SupplierProfile CreateProfile() => SupplierProfile.CreateFromCoreParty(
        TenantId.New(),
        Guid.NewGuid(),
        "SUP-001",
        "مورد",
        "Supplier",
        "company",
        "active");
}
