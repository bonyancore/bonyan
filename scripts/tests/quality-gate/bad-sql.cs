namespace QualityGateFixtures;

public sealed class BadSql { public void Run(string id) { var sql = CommandText = $"SELECT * FROM t WHERE id = {id}"; } }
