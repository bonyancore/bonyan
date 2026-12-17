namespace QualityGateFixtures;

public sealed class BadSkip { [Fact(Skip = "no")] public void Test() { } }
