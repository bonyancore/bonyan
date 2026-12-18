using System.Text.Json.Serialization;

namespace Construction.Contracts.Contracts.Dtos;

public sealed record GuaranteeDto(
    Guid Id,
    string GuaranteeNumber,
    Guid ContractId,
    Guid ProjectId,
    string GuaranteeType,
    Guid BankPartyId,
    string BankRef,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] decimal? Amount,
    string Currency,
    DateOnly IssueDate,
    DateOnly ExpiryDate,
    string Status,
    bool ReducesWithAdvance,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] decimal? CurrentAmount,
    Guid? RenewedFromId,
    DateOnly? ReleaseDate,
    bool AlertSent30,
    bool AlertSent7,
    Guid? FileId,
    Guid? CreatedBy,
    DateTime CreatedAt,
    uint RowVersion);

public sealed record GuaranteeListResponse(
    IReadOnlyList<GuaranteeDto> Items);

public sealed record CreateGuaranteeRequest(
    Guid ContractId,
    string GuaranteeType,
    Guid BankPartyId,
    string BankRef,
    decimal Amount,
    DateOnly IssueDate,
    DateOnly ExpiryDate,
    bool ReducesWithAdvance = false,
    Guid? FileId = null);

public sealed record UpdateGuaranteeRequest(
    Guid? BankPartyId = null,
    string? BankRef = null,
    decimal? Amount = null,
    DateOnly? IssueDate = null,
    DateOnly? ExpiryDate = null,
    bool? ReducesWithAdvance = null,
    Guid? FileId = null);

public sealed record RenewGuaranteeRequest(
    DateOnly NewExpiryDate,
    decimal? NewAmount = null,
    string? NewBankRef = null,
    Guid? FileId = null,
    string? Note = null);

public sealed record ReleaseGuaranteeRequest(
    DateOnly ReleaseDate,
    Guid FileId,
    string? Reason = null);

public sealed record CallGuaranteeRequest(
    string Reason,
    Guid? FileId = null);

