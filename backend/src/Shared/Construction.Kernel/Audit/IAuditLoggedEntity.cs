namespace Construction.Kernel.Audit;

/// <summary>
/// Opt-in marker for EF Core entities whose mutations are automatically captured by
/// <c>AuditLogSaveChangesInterceptor</c> and persisted to <c>platform.audit_log</c>
/// within the caller's explicit transaction (PLT-109).
/// </summary>
public interface IAuditLoggedEntity
{
    /// <summary>Logical entity type name recorded in <c>platform.audit_log.entity_type</c>.</summary>
    string AuditEntityType { get; }

    /// <summary>
    /// Single-column UUID primary key when available; <c>null</c> for composite-key entities
    /// (whose key fields are still captured in <c>before</c>/<c>after</c> JSON).
    /// </summary>
    Guid? AuditEntityId { get; }

    /// <summary>Optional owning project identifier for project-scoped audit search.</summary>
    Guid? AuditProjectId => null;

    /// <summary>Owning module code (e.g. <c>"platform"</c>, <c>"procurement"</c>).</summary>
    string AuditModuleCode => "platform";
}

