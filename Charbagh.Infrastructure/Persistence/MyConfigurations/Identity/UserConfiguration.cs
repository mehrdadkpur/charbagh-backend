using Charbagh.Domain.Entities.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Charbagh.Infrastructure.Persistence.MyConfigurations.Identity;

public sealed class UserConfiguration : IEntityTypeConfiguration<User>
{
    public void Configure(EntityTypeBuilder<User> builder)
    {
        builder.HasIndex(x => x.NationalIdentificationNumber)
            .IsUnique();

        builder.Property(x => x.Mobile)
            .IsRequired()
            .HasMaxLength(20);

        builder.HasIndex(x => x.Mobile)
            .IsUnique();
           
        builder.Property(x => x.GuardianFirstName).HasMaxLength(100);
        builder.Property(x => x.GuardianLastName).HasMaxLength(100);
        builder.Property(x => x.GuardianMobile).HasMaxLength(20);

        builder.Property(x => x.SecurityStamp)
            .IsRequired()
            .HasMaxLength(100);

        builder.ToTable("Users")
        .HasOne(x => x.Nationality)
        .WithMany(x => x.Users)
        .HasForeignKey(x => x.NationalityId)
        .OnDelete(DeleteBehavior.Restrict);

    }
}