namespace Construction.Planning.Core.Application.Ports;

/// <summary>
/// Calendar arithmetic consumed by Planning. Calendar ownership and data remain in Core; the
/// production adapter must use Core's calendar contract rather than store a competing calendar.
/// </summary>
public interface IWorkingCalendar
{
    DateOnly NextWorkingDay(Guid projectId, DateOnly date);

    DateOnly PreviousWorkingDay(Guid projectId, DateOnly date);

    DateOnly AddWorkingDays(Guid projectId, DateOnly date, int offset);

    int DifferenceInWorkingDays(Guid projectId, DateOnly from, DateOnly to);
}
