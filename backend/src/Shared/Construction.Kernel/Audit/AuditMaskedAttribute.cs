namespace Construction.Kernel.Audit;

/// <summary>
/// Marks a property on an <see cref="IAuditLoggedEntity"/> whose value must be masked as <c>"***"</c>
/// before hashing and persisting to <c>platform.audit_log</c> (Spec 01 §6.4 BR-PLT-34).
/// </summary>
[AttributeUsage(AttributeTargets.Property, Inherited = true, AllowMultiple = false)]
public sealed class AuditMaskedAttribute : Attribute;

