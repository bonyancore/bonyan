using Construction.Platform.Core.Domain.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Construction.Platform.Infrastructure.Persistence.Configurations;

public sealed class UserInvitationConfiguration : IEntityTypeConfiguration<UserInvitation>
{
    public void Configure(EntityTypeBuilder<UserInvitation> builder)
    {
        builder.ToTable("user_invitations", PlatformDbContext.Schema, t =>
        {
            t.HasCheckConstraint("ck_user_invitations_channel", "channel IN ('email')");
            t.HasCheckConstraint("ck_user_invitations_sent_count", "sent_count >= 1");
        });

        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Property(x => x.TenantId).IsRequired();
        builder.Property(x => x.UserId).IsRequired();
        builder.Property(x => x.TokenHash).HasMaxLength(128).IsRequired();
        builder.Property(x => x.Channel).HasMaxLength(32).IsRequired().HasDefaultValue(UserInvitation.EmailChannel);
        builder.Property(x => x.ExpiresAt).IsRequired();
        builder.Property(x => x.AcceptedAt);
        builder.Property(x => x.RevokedAt);
        builder.Property(x => x.SentCount).IsRequired().HasDefaultValue(1);
        builder.Property(x => x.DeliveredAt);
        builder.Property(x => x.ProviderMessageId).HasMaxLength(200);
        builder.Property(x => x.CreatedAt).IsRequired();

        builder.HasIndex(x => x.TokenHash)
            .IsUnique()
            .HasDatabaseName("ux_user_invitations_token_hash");

        builder.HasIndex(x => x.UserId)
            .HasDatabaseName("ix_user_invitations_active_user")
            .HasFilter("accepted_at IS NULL AND revoked_at IS NULL");

        builder.HasOne<User>()
            .WithMany()
            .HasForeignKey(x => new { x.TenantId, x.UserId })
            .HasPrincipalKey(u => new { u.TenantId, u.Id })
            .HasConstraintName("fk_user_invitations_tenant_user")
            .OnDelete(DeleteBehavior.Cascade);
    }
}
