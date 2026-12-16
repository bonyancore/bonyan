using Construction.Kernel;

namespace Construction.Cash.Core.Domain;

/// <summary>
/// CSH-202: persisted metadata for the latest successful forecast refresh of one project.
/// InputVersion is a per-project successful-refresh sequence. InputFingerprint is a
/// deterministic SHA-256 hash of the exact inputs used. ConsumedDirtyVersion is kept separate
/// from InputVersion so Dirty markers and forecast snapshots stay conceptually independent.
/// </summary>
public sealed class ForecastSnapshot
{
    public const int InputFingerprintLength = 64;

    public Guid Id { get; private set; }
    public Guid TenantId { get; private set; }
    public Guid ProjectId { get; private set; }
    public long InputVersion { get; private set; }
    public string InputFingerprint { get; private set; } = default!;
    public long? ConsumedDirtyVersion { get; private set; }
    public DateTimeOffset LastRefreshedAt { get; private set; }
    public DateOnly StartWeek { get; private set; }
    public int Weeks { get; private set; }
    public decimal FloorAmount { get; private set; }
    public long RowVersion { get; private set; }

    private ForecastSnapshot() { }

    public static ForecastSnapshot Create(
        Guid tenantId,
        Guid projectId,
        string inputFingerprint,
        long? consumedDirtyVersion,
        DateTimeOffset lastRefreshedAt,
        DateOnly startWeek,
        int weeks,
        decimal floorAmount)
    {
        Validate(inputFingerprint, startWeek, weeks, floorAmount);
        return new ForecastSnapshot
        {
            Id = Ids.New(),
            TenantId = tenantId,
            ProjectId = projectId,
            InputVersion = 1,
            InputFingerprint = inputFingerprint,
            ConsumedDirtyVersion = consumedDirtyVersion,
            LastRefreshedAt = lastRefreshedAt,
            StartWeek = startWeek,
            Weeks = weeks,
            FloorAmount = floorAmount,
            RowVersion = 0
        };
    }

    public void RecordSuccess(
        string inputFingerprint,
        long? consumedDirtyVersion,
        DateTimeOffset lastRefreshedAt,
        DateOnly startWeek,
        int weeks,
        decimal floorAmount)
    {
        Validate(inputFingerprint, startWeek, weeks, floorAmount);
        InputVersion++;
        InputFingerprint = inputFingerprint;
        ConsumedDirtyVersion = consumedDirtyVersion;
        LastRefreshedAt = lastRefreshedAt;
        StartWeek = startWeek;
        Weeks = weeks;
        FloorAmount = floorAmount;
        RowVersion++;
    }

    private static void Validate(string inputFingerprint, DateOnly startWeek, int weeks, decimal floorAmount)
    {
        if (string.IsNullOrWhiteSpace(inputFingerprint) || inputFingerprint.Length != InputFingerprintLength)
            throw new ArgumentException("Input fingerprint must be a 64-character hash.", nameof(inputFingerprint));
        ArgumentOutOfRangeException.ThrowIfEqual(startWeek, default);
        if (weeks is < 1 or > 52)
            throw new ArgumentOutOfRangeException(nameof(weeks));
        ArgumentOutOfRangeException.ThrowIfNegative(floorAmount);
    }
}
