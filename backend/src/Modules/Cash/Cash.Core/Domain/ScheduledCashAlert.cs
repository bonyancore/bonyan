using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Construction.Cash.Contracts;

namespace Construction.Cash.Core.Domain;

/// <summary>CSH-208 alert kinds emitted by the daily scheduled scan.</summary>
public static class CashAlertTypes
{
    public const string ReceivableOverdue = "receivable_overdue";
    public const string PayableDue = "payable_due";
    public const string ChequeDue = "cheque_due";
}

/// <summary>One alert candidate detected for a tenant-local day. Used for idempotent delivery.</summary>
public sealed record CashAlertCandidate(
    string AlertType,
    Guid EntityId,
    Guid? ProjectId,
    DateOnly AlertDate,
    DateOnly ReferenceDate,
    int DaysDelta,
    decimal Amount,
    string Currency,
    string Reference,
    string? SecondaryReference = null,
    string? Direction = null);

/// <summary>
/// CSH-208 pure rules for overdue receivables, due payables and cheque maturity reminders.
/// </summary>
public static class CashScheduledAlertRules
{
    public const int DefaultReminderDays = 7;

    /// <summary>
    /// The effective expected date is the latest override's new date when overrides exist;
    /// otherwise the receivable's stored expected date.
    /// </summary>
    public static DateOnly EffectiveExpectedDate(
        Receivable receivable,
        IEnumerable<ReceivableDateOverride>? overrides)
    {
        ArgumentNullException.ThrowIfNull(receivable);

        var latest = overrides?
            .Where(o => o.ReceivableId == receivable.Id && o.TenantId == receivable.TenantId)
            .OrderByDescending(o => o.CreatedAt)
            .ThenByDescending(o => o.Id)
            .FirstOrDefault();

        return latest?.NewExpectedDate ?? receivable.ExpectedDate;
    }

    public static CashAlertCandidate? DetectReceivableOverdue(
        Receivable receivable,
        IEnumerable<ReceivableDateOverride>? overrides,
        DateOnly today)
    {
        ArgumentNullException.ThrowIfNull(receivable);

        if (receivable.Received || receivable.WrittenOff)
        {
            return null;
        }

        var effectiveDate = EffectiveExpectedDate(receivable, overrides);
        if (effectiveDate >= today)
        {
            return null;
        }

        var outstanding = receivable.AmountBase - (receivable.ReceivedAmountBase ?? 0m);
        if (outstanding <= 0m)
        {
            return null;
        }

        return new CashAlertCandidate(
            CashAlertTypes.ReceivableOverdue,
            receivable.Id,
            receivable.ProjectId,
            today,
            effectiveDate,
            effectiveDate.DayNumber - today.DayNumber,
            outstanding,
            receivable.Currency,
            receivable.SourceType);
    }

    public static CashAlertCandidate? DetectPayableDue(
        Payable payable,
        DateOnly today,
        int reminderWindowDays)
    {
        ArgumentNullException.ThrowIfNull(payable);
        EnsureWindow(reminderWindowDays);

        if (payable.Paid
            || payable.Status == PayableStatuses.Disputed
            || payable.Status == PayableStatuses.Cancelled)
        {
            return null;
        }

        if (payable.DueDate > today.AddDays(reminderWindowDays))
        {
            return null;
        }

        return new CashAlertCandidate(
            CashAlertTypes.PayableDue,
            payable.Id,
            payable.ProjectId,
            today,
            payable.DueDate,
            payable.DueDate.DayNumber - today.DayNumber,
            payable.AmountBase,
            payable.Currency,
            payable.SourceType,
            Direction: payable.Status);
    }

    public static CashAlertCandidate? DetectChequeDue(
        Cheque cheque,
        DateOnly today,
        int reminderWindowDays)
    {
        ArgumentNullException.ThrowIfNull(cheque);
        EnsureWindow(reminderWindowDays);

        if (cheque.Status is not (Cheque.StatusPending or Cheque.StatusDeposited))
        {
            return null;
        }

        if (cheque.DueDate > today.AddDays(reminderWindowDays))
        {
            return null;
        }

        return new CashAlertCandidate(
            CashAlertTypes.ChequeDue,
            cheque.Id,
            cheque.ProjectId,
            today,
            cheque.DueDate,
            cheque.DueDate.DayNumber - today.DayNumber,
            cheque.Amount,
            cheque.Currency,
            cheque.ChequeNumber,
            SecondaryReference: cheque.CounterpartyName,
            Direction: cheque.Direction);
    }

    /// <summary>Stable per-tenant alert key (tenant isolation is also enforced by RLS).</summary>
    public static string DedupeKey(string alertType, Guid entityId, DateOnly alertDate)
    {
        if (string.IsNullOrWhiteSpace(alertType))
        {
            throw new ArgumentException("Alert type is required.", nameof(alertType));
        }

        return string.Create(
            CultureInfo.InvariantCulture,
            $"cash.{alertType}:{entityId:N}:{alertDate:yyyy-MM-dd}");
    }

    /// <summary>Deterministic notification intent id so a repeated enqueue cannot create a second row.</summary>
    public static Guid DeterministicIntentId(Guid tenantId, string dedupeKey)
    {
        var input = $"cash-alert:{tenantId:N}:{dedupeKey}";
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(input));
        return new Guid(hash.AsSpan(0, 16));
    }

    private static void EnsureWindow(int reminderWindowDays)
    {
        if (reminderWindowDays < 0)
        {
            throw new ArgumentOutOfRangeException(
                nameof(reminderWindowDays), "Reminder window cannot be negative.");
        }
    }
}
