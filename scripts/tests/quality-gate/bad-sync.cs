namespace QualityGateFixtures;

public sealed class BadSyncOverAsync { public int Run(Task<int> t) => t.Result; }
