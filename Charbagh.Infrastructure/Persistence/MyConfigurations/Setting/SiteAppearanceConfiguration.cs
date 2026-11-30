using Charbagh.Domain.Entities.Settings;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Charbagh.Infrastructure.Persistence.Configurations;

public sealed class SiteAppearanceConfiguration : IEntityTypeConfiguration<SiteAppearance>
{
    public void Configure(EntityTypeBuilder<SiteAppearance> builder)
    {
        builder.ToTable("SiteAppearance");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Property(x => x.ActivePaletteId).IsRequired().HasMaxLength(64);
        builder.Property(x => x.UpdatedAtUtc).IsRequired();
        builder.HasData(SiteAppearance.CreateDefault());
    }
}
