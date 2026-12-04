namespace Construction.Modules;

/// <summary>
/// Endpoint metadata identifying the owning module code (e.g. "platform", "core").
/// </summary>
public sealed record ModuleCodeEndpointMetadata(string ModuleCode);

/// <summary>
/// Explicit narrow opt-in metadata marking an endpoint as a read-only data export endpoint
/// permitted when the owning module is in <c>read_only</c> status (Spec 17 §5.1).
/// </summary>
public sealed record AllowReadOnlyExportEndpointMetadata;

/// <summary>
/// Explicit narrow opt-in metadata marking a tenant-level data export endpoint
/// permitted even when a module is in <c>suspended</c> status (Spec 17 §5.1, BR-CTL-03).
/// </summary>
public sealed record AllowSuspendedTenantExportEndpointMetadata;
