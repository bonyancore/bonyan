namespace QualityGateFixtures;

public sealed class BadAsyncVoid { public async void Run() => await Task.CompletedTask; }
