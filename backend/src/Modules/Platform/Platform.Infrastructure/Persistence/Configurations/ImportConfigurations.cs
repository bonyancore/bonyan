using Construction.Platform.Contracts;
using Construction.Platform.Core.Domain.Imports;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Construction.Platform.Infrastructure.Persistence.Configurations;

/// <summary>Spec 01 §4.10: the global import-type registry, written only by the synchroniser.</summary>
public sealed class ImportTypeConfiguration : IEntityTypeConfiguration<ImportType>
{
    public void Configure(EntityTypeBuilder<ImportType> builder)
    {
        builder.ToTable("import_types", PlatformDbContext.Schema);

        builder.HasKey(x => x.Code);
        builder.Property(x => x.Code).HasColumnName("code").HasMaxLength(100).IsRequired();
        builder.Property(x => x.OwnerModule).HasColumnName("owner_module").HasMaxLength(50).IsRequired();
        builder.Property(x => x.NameAr).HasColumnName("name_ar").HasMaxLength(200).IsRequired();
        builder.Property(x => x.NameEn).HasColumnName("name_en").HasMaxLength(200).IsRequired();
        builder.Property(x => x.PermissionCode).HasColumnName("permission_code").HasMaxLength(150).IsRequired();
        builder.Property(x => x.Columns).HasColumnName("columns").HasColumnType("jsonb").IsRequired();
        builder.Property(x => x.SupportsSkipErrors).HasColumnName("supports_skip_errors").IsRequired();
        builder.Property(x => x.MaxRows).HasColumnName("max_rows").IsRequired();
        builder.Property(x => x.RequiresSecondVerification)
            .HasColumnName("requires_second_verification").IsRequired();
        builder.Property(x => x.TemplateFileId).HasColumnName("template_file_id");
        builder.Property(x => x.SyncedAt)
            .HasColumnName("synced_at").HasColumnType("timestamp with time zone").IsRequired();
    }
}

public sealed class ImportBatchConfiguration : IEntityTypeConfiguration<ImportBatch>
{
    public void Configure(EntityTypeBuilder<ImportBatch> builder)
    {
        builder.ToTable("import_batches", PlatformDbContext.Schema);

        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).HasColumnName("id").IsRequired();
        builder.Property(x => x.TenantId).HasColumnName("tenant_id").IsRequired();
        builder.Property(x => x.Number).HasColumnName("number").HasMaxLength(40).IsRequired();
        builder.Property(x => x.ImportType).HasColumnName("import_type").HasMaxLength(100).IsRequired();
        builder.Property(x => x.ProjectId).HasColumnName("project_id");
        builder.Property(x => x.SourceFileId).HasColumnName("source_file_id").IsRequired();
        builder.Property(x => x.SourceLabel).HasColumnName("source_label").HasMaxLength(500);
        builder.Property(x => x.SourceSha256).HasColumnName("source_sha256").HasMaxLength(64);
        builder.Property(x => x.Status)
            .HasColumnName("status").HasMaxLength(20).IsRequired()
            .HasConversion(
                status => ImportBatchRules.ToWire(status),
                value => Enum.Parse<ImportBatchStatus>(ToPascal(value), ignoreCase: true));
        builder.Property(x => x.Mode)
            .HasColumnName("mode").HasMaxLength(20).IsRequired()
            .HasConversion(
                mode => ImportBatchRules.ToWire(mode),
                value => value == "skip_errors" ? ImportMode.SkipErrors : ImportMode.AllOrNothing);
        builder.Property(x => x.Mapping).HasColumnName("mapping").HasColumnType("jsonb");
        builder.Property(x => x.Options).HasColumnName("options").HasColumnType("jsonb");
        builder.Property(x => x.RowsTotal).HasColumnName("rows_total").IsRequired();
        builder.Property(x => x.RowsOk).HasColumnName("rows_ok").IsRequired();
        builder.Property(x => x.RowsError).HasColumnName("rows_error").IsRequired();
        builder.Property(x => x.RowsWarning).HasColumnName("rows_warning").IsRequired();
        builder.Property(x => x.RowsCommitted).HasColumnName("rows_committed").IsRequired();
        builder.Property(x => x.VerificationStatus)
            .HasColumnName("verification_status").HasMaxLength(20).IsRequired()
            .HasConversion(
                status => ImportBatchRules.ToWire(status),
                value => Enum.Parse<ImportVerificationStatus>(ToPascal(value), ignoreCase: true));
        builder.Property(x => x.VerifiedBy).HasColumnName("verified_by");
        builder.Property(x => x.VerifiedAt).HasColumnName("verified_at").HasColumnType("timestamp with time zone");
        builder.Property(x => x.StartedAt).HasColumnName("started_at").HasColumnType("timestamp with time zone");
        builder.Property(x => x.CommittedAt).HasColumnName("committed_at").HasColumnType("timestamp with time zone");
        builder.Property(x => x.ErrorReportFileId).HasColumnName("error_report_file_id");
        builder.Property(x => x.CommittedBy).HasColumnName("committed_by");
        builder.Property(x => x.CreatedBy).HasColumnName("created_by");
        builder.Property(x => x.CreatedAt)
            .HasColumnName("created_at").HasColumnType("timestamp with time zone").IsRequired();
        builder.Property(x => x.UpdatedAt)
            .HasColumnName("updated_at").HasColumnType("timestamp with time zone").IsRequired();

        builder.HasIndex(x => new { x.TenantId, x.ImportType, x.CreatedAt })
            .HasDatabaseName("ix_import_batches_tenant_type_created");
        builder.HasIndex(x => new { x.TenantId, x.Status })
            .HasDatabaseName("ix_import_batches_tenant_status");
        builder.HasIndex(x => new { x.TenantId, x.Number })
            .HasDatabaseName("ux_import_batches_tenant_number")
            .IsUnique();
    }

    private static string ToPascal(string wire) =>
        wire switch
        {
            "preview_ready" => "PreviewReady",
            "all_or_nothing" => "AllOrNothing",
            _ => char.ToUpperInvariant(wire[0]) + wire[1..]
        };
}

public sealed class ImportRowConfiguration : IEntityTypeConfiguration<ImportRow>
{
    public void Configure(EntityTypeBuilder<ImportRow> builder)
    {
        builder.ToTable("import_rows", PlatformDbContext.Schema);

        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).HasColumnName("id").IsRequired();
        builder.Property(x => x.TenantId).HasColumnName("tenant_id").IsRequired();
        builder.Property(x => x.BatchId).HasColumnName("batch_id").IsRequired();
        builder.Property(x => x.RowNo).HasColumnName("row_no").IsRequired();
        builder.Property(x => x.Raw).HasColumnName("raw").HasColumnType("jsonb").IsRequired();
        builder.Property(x => x.Parsed).HasColumnName("parsed").HasColumnType("jsonb");
        builder.Property(x => x.Status)
            .HasColumnName("status").HasMaxLength(20).IsRequired()
            .HasConversion(
                status => ImportBatchRules.ToWire(status),
                value => Enum.Parse<ImportRowStatus>(ToPascal(value), ignoreCase: true));
        builder.Property(x => x.EntityId).HasColumnName("entity_id");

        builder.HasIndex(x => new { x.BatchId, x.RowNo })
            .HasDatabaseName("ux_import_rows_batch_row")
            .IsUnique();
        builder.HasIndex(x => new { x.TenantId, x.BatchId })
            .HasDatabaseName("ix_import_rows_tenant_batch");
    }

    private static string ToPascal(string wire) =>
        char.ToUpperInvariant(wire[0]) + wire[1..];
}

public sealed class ImportRowErrorConfiguration : IEntityTypeConfiguration<ImportRowError>
{
    public void Configure(EntityTypeBuilder<ImportRowError> builder)
    {
        builder.ToTable("import_row_errors", PlatformDbContext.Schema);

        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).HasColumnName("id").IsRequired();
        builder.Property(x => x.TenantId).HasColumnName("tenant_id").IsRequired();
        builder.Property(x => x.BatchId).HasColumnName("batch_id").IsRequired();
        builder.Property(x => x.RowNo).HasColumnName("row_no").IsRequired();
        builder.Property(x => x.ColumnKey).HasColumnName("column_key").HasMaxLength(100);
        builder.Property(x => x.Severity)
            .HasColumnName("severity").HasMaxLength(10).IsRequired()
            .HasConversion(
                severity => severity == ImportSeverity.Warning ? "warning" : "error",
                value => value == "warning" ? ImportSeverity.Warning : ImportSeverity.Error);
        builder.Property(x => x.Code).HasColumnName("code").HasMaxLength(100).IsRequired();
        builder.Property(x => x.Params).HasColumnName("params").HasColumnType("jsonb");
        builder.Property(x => x.MessageAr).HasColumnName("message_ar").HasMaxLength(500).IsRequired();
        builder.Property(x => x.MessageEn).HasColumnName("message_en").HasMaxLength(500).IsRequired();

        builder.HasIndex(x => new { x.BatchId, x.RowNo })
            .HasDatabaseName("ix_import_row_errors_batch_row");
    }
}
