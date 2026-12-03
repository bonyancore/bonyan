namespace QualityGateFixtures;

public sealed class BadRandom { public int Next() => new Random().Next(); }
