using Charbagh.Domain.Entities.Branches;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Charbagh.Infrastructure.Persistence.MyConfigurations.Branches;

public sealed class BranchCalendarClosureConfiguration : IEntityTypeConfiguration<BranchCalendarClosure>
{
    public void Configure(EntityTypeBuilder<BranchCalendarClosure> builder)
    {
        builder.ToTable("BranchCalendarClosures");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Date).HasColumnType("date").IsRequired();
        builder.Property(x => x.Reason).HasMaxLength(300).IsRequired();
        builder.Property(x => x.IsActive).IsRequired();
        builder.HasIndex(x => new { x.BranchId, x.Date }).IsUnique().HasFilter("[IsActive] = 1");
        builder.HasIndex(x => x.CreatedByUserId);
        builder.HasOne(x => x.Branch).WithMany().HasForeignKey(x => x.BranchId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne(x => x.CreatedByUser).WithMany().HasForeignKey(x => x.CreatedByUserId).OnDelete(DeleteBehavior.Restrict);
    }
}
