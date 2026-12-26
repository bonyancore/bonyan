using Construction.Platform.Core.Domain.Identity;
using Construction.Platform.Core.Domain.SavedViews;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Construction.Platform.Infrastructure.Persistence.Configurations;

/// <summary>
/// EF Core mapping for <c>platform.saved_views</c> (PLT-226/227).
/// </summary>
public sealed class SavedViewConfiguration : IEntityTypeConfiguration<SavedView>
{
    public void Configure(EntityTypeBuilder<SavedView> builder)
    {
        builder.ToTable("saved_views", PlatformDbContext.Schema, t =>
        {
            t.HasCheckConstraint("ck_saved_views_module_nonempty", "char_length(btrim(module)) > 0");
            t.HasCheckConstraint("ck_saved_views_view_key_nonempty", "char_length(btrim(view_key)) > 0");
            t.HasCheckConstraint("ck_saved_views_name_nonempty", "char_length(btrim(name)) > 0");
            t.HasCheckConstraint("ck_saved_views_state_object", "jsonb_typeof(state_json) = 'object'");
        });

        builder.HasKey(v => v.Id);
        builder.Property(v => v.Id).ValueGeneratedNever();

        builder.Property(v => v.TenantId).IsRequired();
        builder.Property(v => v.UserId).IsRequired();

        builder.Property(v => v.Module)
            .IsRequired()
            .HasMaxLength(SavedView.MaxModuleLength);

        builder.Property(v => v.ViewKey)
            .IsRequired()
            .HasMaxLength(SavedView.MaxViewKeyLength);

        builder.Property(v => v.Name)
            .IsRequired()
            .HasMaxLength(SavedView.MaxNameLength);

        builder.Property(v => v.StateJson)
            .IsRequired()
            .HasColumnType("jsonb")
            .HasDefaultValueSql("'{}'::jsonb");

        builder.Property(v => v.IsShared)
            .IsRequired()
            .HasDefaultValue(false);

        builder.Property(v => v.IsDefault)
            .IsRequired()
            .HasDefaultValue(false);

        builder.Property(v => v.RowVersion)
            .IsRequired()
            .HasDefaultValue(1)
            .IsConcurrencyToken();

        builder.Property(v => v.CreatedAt).IsRequired();
        builder.Property(v => v.UpdatedAt).IsRequired();

        builder.HasIndex(v => new { v.TenantId, v.UserId, v.Module, v.ViewKey })
            .HasDatabaseName("ix_saved_views_tenant_user_scope");

        builder.HasIndex(v => new { v.TenantId, v.Module, v.ViewKey })
            .HasFilter("is_shared = true")
            .HasDatabaseName("ix_saved_views_tenant_shared_scope");

        builder.HasIndex(v => new { v.TenantId, v.UserId, v.Module, v.ViewKey })
            .IsUnique()
            .HasFilter("is_default = true")
            .HasDatabaseName("ux_saved_views_user_default");

        builder.HasOne<User>()
            .WithMany()
            .HasForeignKey(v => new { v.TenantId, v.UserId })
            .HasPrincipalKey(u => new { u.TenantId, u.Id })
            .OnDelete(DeleteBehavior.Cascade);
    }
}
