namespace Construction.Contracts.Core.Domain;

public enum ContractType
{
    Measure = 1,
    LumpSum = 2,
    CostPlus = 3,
    DesignBuild = 4
}

public enum ContractStatus
{
    Draft = 1,
#pragma warning disable CA1720 // Identifier matches domain terminology from Spec 09
    Signed = 2,
#pragma warning restore CA1720
    Active = 3,
    Suspended = 4,
    Completed = 5,
    Terminated = 6,
    Closed = 7
}

public enum BoqItemKind
{
    Group = 1,
    Item = 2,
    Provisional = 3,
    Daywork = 4
}

public static class ContractEnumExtensions
{
    public static string ToDbString(this ContractType value) => value switch
    {
        ContractType.Measure => "measure",
        ContractType.LumpSum => "lump_sum",
        ContractType.CostPlus => "cost_plus",
        ContractType.DesignBuild => "design_build",
        _ => throw new ArgumentOutOfRangeException(nameof(value), value, null)
    };

    public static bool TryParseContractType(string? raw, out ContractType value)
    {
        switch (raw?.Trim().ToLowerInvariant())
        {
            case "measure":
                value = ContractType.Measure;
                return true;
            case "lump_sum":
                value = ContractType.LumpSum;
                return true;
            case "cost_plus":
                value = ContractType.CostPlus;
                return true;
            case "design_build":
                value = ContractType.DesignBuild;
                return true;
            default:
                value = default;
                return false;
        }
    }

    public static bool IsSupportedInR1(this ContractType value) =>
        value is ContractType.Measure or ContractType.LumpSum;

    public static string ToDbString(this ContractStatus value) => value switch
    {
        ContractStatus.Draft => "draft",
        ContractStatus.Signed => "signed",
        ContractStatus.Active => "active",
        ContractStatus.Suspended => "suspended",
        ContractStatus.Completed => "completed",
        ContractStatus.Terminated => "terminated",
        ContractStatus.Closed => "closed",
        _ => throw new ArgumentOutOfRangeException(nameof(value), value, null)
    };

    public static bool TryParseContractStatus(string? raw, out ContractStatus value)
    {
        switch (raw?.Trim().ToLowerInvariant())
        {
            case "draft":
                value = ContractStatus.Draft;
                return true;
            case "signed":
                value = ContractStatus.Signed;
                return true;
            case "active":
                value = ContractStatus.Active;
                return true;
            case "suspended":
                value = ContractStatus.Suspended;
                return true;
            case "completed":
                value = ContractStatus.Completed;
                return true;
            case "terminated":
                value = ContractStatus.Terminated;
                return true;
            case "closed":
                value = ContractStatus.Closed;
                return true;
            default:
                value = default;
                return false;
        }
    }

    public static bool IsPricedLeaf(this BoqItemKind value) =>
        value is BoqItemKind.Item or BoqItemKind.Provisional or BoqItemKind.Daywork;

    public static string ToDbString(this BoqItemKind value) => value switch
    {
        BoqItemKind.Group => "group",
        BoqItemKind.Item => "item",
        BoqItemKind.Provisional => "provisional",
        BoqItemKind.Daywork => "daywork",
        _ => throw new ArgumentOutOfRangeException(nameof(value), value, null)
    };

    public static bool TryParseBoqItemKind(string? raw, out BoqItemKind value)
    {
        switch (raw?.Trim().ToLowerInvariant())
        {
            case "group":
                value = BoqItemKind.Group;
                return true;
            case "item":
                value = BoqItemKind.Item;
                return true;
            case "provisional":
                value = BoqItemKind.Provisional;
                return true;
            case "daywork":
                value = BoqItemKind.Daywork;
                return true;
            default:
                value = default;
                return false;
        }
    }

    public static ContractType ParseContractTypeOrDefault(string? raw) =>
        TryParseContractType(raw, out var parsed) ? parsed : ContractType.Measure;

    public static ContractStatus ParseContractStatusOrDefault(string? raw) =>
        TryParseContractStatus(raw, out var parsed) ? parsed : ContractStatus.Draft;

    public static BoqItemKind ParseBoqItemKind(string? raw) =>
        TryParseBoqItemKind(raw, out var parsed)
            ? parsed
            : throw new InvalidOperationException($"Unsupported BOQ item kind '{raw}'.");
}
