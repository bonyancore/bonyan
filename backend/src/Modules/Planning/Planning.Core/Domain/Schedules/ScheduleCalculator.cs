using Construction.Kernel;
using Construction.Planning.Core.Application.Ports;

namespace Construction.Planning.Core.Domain.Schedules;

public sealed record ScheduleActivityInput(
    Guid Id,
    ActivityType Type,
    int DurationDays,
    Guid? ParentActivityId = null);

public sealed record ScheduleDependencyInput(
    Guid PredecessorActivityId,
    Guid SuccessorActivityId,
    DependencyType Type,
    int LagDays = 0);

public sealed record CalculatedActivityDates(
    Guid ActivityId,
    DateOnly EarlyStart,
    DateOnly EarlyFinish,
    DateOnly LateStart,
    DateOnly LateFinish,
    int TotalFloatDays,
    bool IsCritical);

public sealed record ScheduleCalculationResult(
    IReadOnlyList<CalculatedActivityDates> Activities,
    DateOnly ProjectFinish,
    int CriticalActivityCount,
    int NegativeFloatActivityCount);

/// <summary>Deterministic CPM calculation. Calendar data is supplied by Core through a port.</summary>
public static class ScheduleCalculator
{
    public static ScheduleCalculationResult Calculate(
        Guid projectId,
        DateOnly scheduleStart,
        IReadOnlyCollection<ScheduleActivityInput> activities,
        IReadOnlyCollection<ScheduleDependencyInput> dependencies,
        IWorkingCalendar calendar)
    {
        ArgumentNullException.ThrowIfNull(activities);
        ArgumentNullException.ThrowIfNull(dependencies);
        ArgumentNullException.ThrowIfNull(calendar);

        if (projectId == Guid.Empty || scheduleStart == default)
            throw new DomainRuleViolation("planning.schedule_identity_invalid");

        var allById = activities.ToDictionary(activity => activity.Id);
        if (allById.Count == 0)
            return new ScheduleCalculationResult([], scheduleStart, 0, 0);

        ValidateInputs(allById, dependencies);
        var schedulable = activities.Where(activity => activity.Type != ActivityType.Summary).ToArray();
        var schedulableById = schedulable.ToDictionary(activity => activity.Id);
        var ordered = TopologicalOrder(schedulableById, dependencies);
        var incoming = dependencies.GroupBy(dependency => dependency.SuccessorActivityId)
            .ToDictionary(group => group.Key, group => group.ToArray());
        var outgoing = dependencies.GroupBy(dependency => dependency.PredecessorActivityId)
            .ToDictionary(group => group.Key, group => group.ToArray());

        var early = new Dictionary<Guid, (DateOnly Start, DateOnly Finish)>();
        foreach (var activity in ordered)
        {
            var earliestStart = calendar.NextWorkingDay(projectId, scheduleStart);
            if (incoming.TryGetValue(activity.Id, out var predecessors))
            {
                foreach (var dependency in predecessors)
                {
                    var predecessor = early[dependency.PredecessorActivityId];
                    var requiredStart = RequiredSuccessorStart(projectId, dependency, predecessor, activity, calendar);
                    if (requiredStart > earliestStart)
                        earliestStart = requiredStart;
                }
            }

            earliestStart = calendar.NextWorkingDay(projectId, earliestStart);
            var earlyFinish = Finish(projectId, earliestStart, activity.DurationDays, calendar);
            early.Add(activity.Id, (earliestStart, earlyFinish));
        }

        var projectFinish = early.Values.Max(value => value.Finish);
        var late = new Dictionary<Guid, (DateOnly Start, DateOnly Finish)>();
        foreach (var activity in ordered.AsEnumerable().Reverse())
        {
            var durationOffset = Math.Max(0, activity.DurationDays - 1);
            var latestStart = calendar.AddWorkingDays(projectId, projectFinish, -durationOffset);

            if (outgoing.TryGetValue(activity.Id, out var successors))
            {
                foreach (var dependency in successors)
                {
                    var successor = late[dependency.SuccessorActivityId];
                    var candidate = LatestPredecessorStart(projectId, dependency, successor, activity, calendar);
                    if (candidate < latestStart)
                        latestStart = candidate;
                }
            }

            latestStart = calendar.PreviousWorkingDay(projectId, latestStart);
            var latestFinish = Finish(projectId, latestStart, activity.DurationDays, calendar);
            late.Add(activity.Id, (latestStart, latestFinish));
        }

        var calculated = new Dictionary<Guid, CalculatedActivityDates>();
        foreach (var activity in schedulable)
        {
            var earlyDates = early[activity.Id];
            var lateDates = late[activity.Id];
            var totalFloat = calendar.DifferenceInWorkingDays(projectId, earlyDates.Start, lateDates.Start);
            calculated.Add(activity.Id, new CalculatedActivityDates(
                activity.Id,
                earlyDates.Start,
                earlyDates.Finish,
                lateDates.Start,
                lateDates.Finish,
                totalFloat,
                totalFloat == 0));
        }

        AddSummaryDates(projectId, activities, calculated, calendar);
        var results = calculated.Values.OrderBy(value => value.ActivityId).ToArray();
        return new ScheduleCalculationResult(
            results,
            projectFinish,
            results.Count(value => value.IsCritical),
            results.Count(value => value.TotalFloatDays < 0));
    }

    private static DateOnly RequiredSuccessorStart(
        Guid projectId,
        ScheduleDependencyInput dependency,
        (DateOnly Start, DateOnly Finish) predecessor,
        ScheduleActivityInput successor,
        IWorkingCalendar calendar)
    {
        var finishOffset = Math.Max(0, successor.DurationDays - 1);
        return dependency.Type switch
        {
            DependencyType.FinishToStart => calendar.AddWorkingDays(
                projectId, predecessor.Finish, 1 + dependency.LagDays),
            DependencyType.StartToStart => calendar.AddWorkingDays(
                projectId, predecessor.Start, dependency.LagDays),
            DependencyType.FinishToFinish => calendar.AddWorkingDays(
                projectId,
                calendar.AddWorkingDays(projectId, predecessor.Finish, dependency.LagDays),
                -finishOffset),
            DependencyType.StartToFinish => calendar.AddWorkingDays(
                projectId,
                calendar.AddWorkingDays(projectId, predecessor.Start, dependency.LagDays),
                -finishOffset),
            _ => throw new ArgumentOutOfRangeException(nameof(dependency), dependency.Type, null)
        };
    }

    private static DateOnly LatestPredecessorStart(
        Guid projectId,
        ScheduleDependencyInput dependency,
        (DateOnly Start, DateOnly Finish) successor,
        ScheduleActivityInput predecessor,
        IWorkingCalendar calendar)
    {
        var finishOffset = Math.Max(0, predecessor.DurationDays - 1);
        return dependency.Type switch
        {
            DependencyType.FinishToStart => calendar.AddWorkingDays(
                projectId,
                calendar.AddWorkingDays(projectId, successor.Start, -1 - dependency.LagDays),
                -finishOffset),
            DependencyType.StartToStart => calendar.AddWorkingDays(
                projectId, successor.Start, -dependency.LagDays),
            DependencyType.FinishToFinish => calendar.AddWorkingDays(
                projectId,
                calendar.AddWorkingDays(projectId, successor.Finish, -dependency.LagDays),
                -finishOffset),
            DependencyType.StartToFinish => calendar.AddWorkingDays(
                projectId, successor.Finish, -dependency.LagDays),
            _ => throw new ArgumentOutOfRangeException(nameof(dependency), dependency.Type, null)
        };
    }

    private static DateOnly Finish(
        Guid projectId,
        DateOnly start,
        int durationDays,
        IWorkingCalendar calendar) =>
        durationDays == 0 ? start : calendar.AddWorkingDays(projectId, start, durationDays - 1);

    private static List<ScheduleActivityInput> TopologicalOrder(
        IReadOnlyDictionary<Guid, ScheduleActivityInput> activities,
        IReadOnlyCollection<ScheduleDependencyInput> dependencies)
    {
        var indegree = activities.Keys.ToDictionary(id => id, _ => 0);
        var outgoing = activities.Keys.ToDictionary(id => id, _ => new List<Guid>());
        foreach (var dependency in dependencies)
        {
            indegree[dependency.SuccessorActivityId]++;
            outgoing[dependency.PredecessorActivityId].Add(dependency.SuccessorActivityId);
        }

        var ready = new PriorityQueue<Guid, Guid>();
        foreach (var (id, degree) in indegree)
        {
            if (degree == 0)
                ready.Enqueue(id, id);
        }

        var ordered = new List<ScheduleActivityInput>(activities.Count);
        while (ready.TryDequeue(out var id, out _))
        {
            ordered.Add(activities[id]);
            foreach (var successorId in outgoing[id])
            {
                indegree[successorId]--;
                if (indegree[successorId] == 0)
                    ready.Enqueue(successorId, successorId);
            }
        }

        if (ordered.Count != activities.Count)
            throw new DomainRuleViolation("planning.dependency_cycle");

        return ordered;
    }

    private static void ValidateInputs(
        IReadOnlyDictionary<Guid, ScheduleActivityInput> activities,
        IReadOnlyCollection<ScheduleDependencyInput> dependencies)
    {
        foreach (var activity in activities.Values)
        {
            if (activity.Id == Guid.Empty || activity.Type == ActivityType.Task && activity.DurationDays < 1 ||
                activity.Type == ActivityType.Milestone && activity.DurationDays != 0 ||
                activity.Type == ActivityType.Summary && activity.DurationDays != 0)
                throw new DomainRuleViolation("planning.activity_duration_invalid");
        }

        var pairs = new HashSet<(Guid Predecessor, Guid Successor)>();
        foreach (var dependency in dependencies)
        {
            if (!activities.TryGetValue(dependency.PredecessorActivityId, out var predecessor) ||
                !activities.TryGetValue(dependency.SuccessorActivityId, out var successor) ||
                predecessor.Type == ActivityType.Summary || successor.Type == ActivityType.Summary ||
                dependency.PredecessorActivityId == dependency.SuccessorActivityId)
                throw new DomainRuleViolation("planning.dependency_invalid");

            if (Math.Abs((long)dependency.LagDays) > 365)
                throw new DomainRuleViolation("planning.dependency_lag_invalid");

            if (!pairs.Add((dependency.PredecessorActivityId, dependency.SuccessorActivityId)))
                throw new DomainRuleViolation("planning.dependency_duplicate");
        }
    }

    private static void AddSummaryDates(
        Guid projectId,
        IReadOnlyCollection<ScheduleActivityInput> activities,
        Dictionary<Guid, CalculatedActivityDates> calculated,
        IWorkingCalendar calendar)
    {
        var pending = activities.Where(activity => activity.Type == ActivityType.Summary).ToList();
        while (pending.Count > 0)
        {
            var ready = pending.Where(summary => activities
                    .Where(child => child.ParentActivityId == summary.Id)
                    .All(child => calculated.ContainsKey(child.Id)))
                .ToArray();
            if (ready.Length == 0)
                throw new DomainRuleViolation("planning.summary_children_invalid");

            foreach (var summary in ready)
            {
                var children = activities.Where(child => child.ParentActivityId == summary.Id)
                    .Select(child => calculated[child.Id])
                    .ToArray();
                if (children.Length == 0)
                    throw new DomainRuleViolation("planning.summary_children_required");

                var earlyStart = children.Min(child => child.EarlyStart);
                var earlyFinish = children.Max(child => child.EarlyFinish);
                var lateStart = children.Min(child => child.LateStart);
                var lateFinish = children.Max(child => child.LateFinish);
                var totalFloat = calendar.DifferenceInWorkingDays(projectId, earlyStart, lateStart);
                calculated.Add(summary.Id, new CalculatedActivityDates(
                    summary.Id, earlyStart, earlyFinish, lateStart, lateFinish, totalFloat, totalFloat == 0));
                pending.Remove(summary);
            }
        }
    }
}
