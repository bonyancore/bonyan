namespace Construction.Contracts.Contracts;

/// <summary>
/// Contracts module permissions (Spec 09 §10) scoped to CON-101 (client contracts &amp; BOQ).
/// </summary>
public static class ContractsPermissions
{
    public const string AmountsView = "contracts.amounts.view";

    public const string ContractView = "contracts.contract.view";
    public const string ContractCreate = "contracts.contract.create";
    public const string ContractUpdate = "contracts.contract.update";
    public const string ContractSign = "contracts.contract.sign";
    public const string ContractAmend = "contracts.contract.amend";
    public const string ContractTerminate = "contracts.contract.terminate";

    public const string BoqView = "contracts.boq.view";
    public const string BoqManage = "contracts.boq.manage";
    public const string BoqImport = "contracts.boq.import";
}
