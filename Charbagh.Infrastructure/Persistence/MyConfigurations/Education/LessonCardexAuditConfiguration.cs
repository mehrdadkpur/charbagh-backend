using Charbagh.Domain.Entities.Education.StudentEducation;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Charbagh.Infrastructure.Persistence.Configurations.Education;

public sealed class LessonCardexAuditConfiguration : IEntityTypeConfiguration<LessonCardexAudit>
{
    public void Configure(EntityTypeBuilder<LessonCardexAudit> builder)
    {
        builder.ToTable("LessonCardexAudits");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Action).HasMaxLength(40).IsRequired();
        builder.Property(x => x.Reason).HasMaxLength(1000);

        builder.HasOne(x => x.LessonCardex)
            .WithMany(x => x.Audits)
            .HasForeignKey(x => x.LessonCardexId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne(x => x.PerformedByUser)
            .WithMany()
            .HasForeignKey(x => x.PerformedByUserId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(x => new { x.LessonCardexId, x.OccurredAtUtc });
        builder.HasIndex(x => x.PerformedByUserId);
    }
}
