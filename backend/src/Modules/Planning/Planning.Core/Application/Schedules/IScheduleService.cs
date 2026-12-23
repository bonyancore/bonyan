using Construction.Kernel;
using Construction.Planning.Contracts.Dtos;

namespace Construction.Planning.Core.Application.Schedules;

public interface IScheduleService
{
    Task<Result<ScheduleDto>> GetForProjectAsync(Guid projectId, CancellationToken cancellationToken = default);
    Task<Result<ScheduleDto>> GetAsync(Guid scheduleId, CancellationToken cancellationToken = default);
    Task<Result<ScheduleDto>> CreateAsync(Guid projectId, CreateScheduleRequest request, CancellationToken cancellationToken = default);
    Task<Result<ScheduleDto>> UpdateAsync(Guid scheduleId, uint? expectedRowVersion, UpdateScheduleRequest request, CancellationToken cancellationToken = default);
    Task<Result<ScheduleDto>> FreezeAsync(Guid scheduleId, uint? expectedRowVersion, CancellationToken cancellationToken = default);
    Task<Result<ScheduleDto>> UnfreezeAsync(Guid scheduleId, uint? expectedRowVersion, CancellationToken cancellationToken = default);
    Task<Result<ScheduleDto>> CalculateAsync(Guid scheduleId, uint? expectedRowVersion, CancellationToken cancellationToken = default);
    Task<Result<ScheduleDto>> ImportAsync(Guid scheduleId, uint? expectedRowVersion, ImportScheduleRequest request, CancellationToken cancellationToken = default);
    Task<Result<ActivityDto>> CreateActivityAsync(Guid scheduleId, uint? expectedScheduleRowVersion, CreateActivityRequest request, CancellationToken cancellationToken = default);
    Task<Result<ActivityDto>> UpdateActivityAsync(Guid activityId, uint? expectedRowVersion, UpdateActivityRequest request, CancellationToken cancellationToken = default);
    Task<Result> DeleteActivityAsync(Guid activityId, uint? expectedRowVersion, CancellationToken cancellationToken = default);
    Task<Result<ActivityDependencyDto>> AddDependencyAsync(Guid successorActivityId, uint? expectedRowVersion, CreateDependencyRequest request, CancellationToken cancellationToken = default);
    Task<Result> RemoveDependencyAsync(Guid scheduleId, Guid dependencyId, uint? expectedRowVersion, CancellationToken cancellationToken = default);
}
