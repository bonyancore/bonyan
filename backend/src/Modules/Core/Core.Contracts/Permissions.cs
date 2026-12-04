namespace Construction.Core.Contracts;

public static class CorePermissions
{
    public const string PartyView = "core.party.view";
    public const string PartyCreate = "core.party.create";
    public const string PartyManage = "core.party.manage";
    public const string PartyApprove = "core.party.approve";
    public const string PartyBlock = "core.party.block";
    public const string PartyUnblock = "core.party.unblock";
    public const string PartyUnblockOwnerExecutive = "core.party.unblock.owner_executive";
    public const string PartyBankAccountManage = "core.party.bank_account.manage";
    public const string PartyBankAccountVerify = "core.party.bank_account.verify";
    public const string PartyMerge = "core.party.merge";

    public const string ZoneView   = "core.zone.view";
    public const string ZoneManage = "core.zone.manage";
    public const string ProjectView   = "core.project.view";
    public const string ProjectCreate = "core.project.create";
    public const string ProjectManage = "core.project.manage";
    public const string ProjectClose  = "core.project.close";
    public const string ProjectReopen = "core.project.reopen";

    public const string WorkPackageView   = "core.work_package.view";
    public const string WorkPackageManage = "core.work_package.manage";

    public const string UnitView   = "core.unit.view";
    public const string UnitManage = "core.unit.manage";

    public const string CostCodeView   = "core.cost_code.view";
    public const string CostCodeManage = "core.cost_code.manage";
}
