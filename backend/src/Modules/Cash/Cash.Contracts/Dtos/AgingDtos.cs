namespace Construction.Cash.Contracts.Dtos;

public sealed record AgingBucketDto(
    string Bucket,
    int Count,
    decimal Amount);

public sealed record CurrencyAgingDto(
    string Currency,
    decimal TotalAmount,
    int TotalCount,
    IReadOnlyList<AgingBucketDto> Buckets);

public sealed record AgingReportDto(
    string Kind,
    DateOnly AsOfDate,
    Guid? ProjectId,
    IReadOnlyList<CurrencyAgingDto> ByCurrency);
