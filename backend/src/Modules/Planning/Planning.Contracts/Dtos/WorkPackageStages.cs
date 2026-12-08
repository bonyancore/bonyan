namespace Construction.Planning.Contracts.Dtos;

public sealed record ConfigureWorkPackageStagesInput(IReadOnlyList<WorkPackageStageInput> Stages);
public sealed record WorkPackageStageInput(string Name, decimal WeightPct);
public sealed record WorkPackageStageDto(Guid Id, Guid WorkPackageId, int StageNo, string Name, decimal WeightPct);
