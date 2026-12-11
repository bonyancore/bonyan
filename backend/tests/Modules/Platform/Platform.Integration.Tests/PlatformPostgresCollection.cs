using Xunit;

namespace Construction.Platform.Integration.Tests;

/// <summary>
/// xUnit collection fixture that shares one <see cref="PlatformPostgresFixture"/> across all
/// integration tests that need a live PostgreSQL database (PLT-201, PLT-204, …).
/// </summary>
[CollectionDefinition("PlatformPostgres")]
#pragma warning disable CA1711 // xUnit requires this naming convention for collection definitions
public sealed class PlatformPostgresCollection : ICollectionFixture<PlatformPostgresFixture>;
#pragma warning restore CA1711
