using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using PlanejadorCompras.Domain.Entities;
using PlanejadorCompras.Domain.Rules;

namespace PlanejadorCompras.Infrastructure.Persistence.Configurations;

public sealed class QuotationEmailUsageConfiguration : IEntityTypeConfiguration<QuotationEmailUsage>
{
    public void Configure(EntityTypeBuilder<QuotationEmailUsage> builder)
    {
        builder.ToTable("QuotationEmailUsages");

        builder.HasKey(usage => usage.Id);

        builder.Property(usage => usage.Day)
            .IsRequired();

        builder.Property(usage => usage.Recipient)
            .IsRequired()
            .HasMaxLength(QuotationEmailRules.RecipientMaxLength);

        builder.Property(usage => usage.SentCount)
            .IsRequired();

        builder.Property(usage => usage.UpdatedAt)
            .IsRequired();

        builder.HasOne<User>()
            .WithMany()
            .HasForeignKey(usage => usage.UserId)
            .OnDelete(DeleteBehavior.Cascade);

        // One counter per user, day and recipient; the atomic upsert in the store relies on it.
        builder.HasIndex(usage => new { usage.UserId, usage.Day, usage.Recipient })
            .IsUnique();
    }
}
