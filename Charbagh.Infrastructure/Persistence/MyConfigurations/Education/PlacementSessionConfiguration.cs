using Charbagh.Domain.Entities.Education.StudentEducation;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Charbagh.Infrastructure.Persistence.MyConfigurations.Education;

public sealed class PlacementSessionConfiguration : IEntityTypeConfiguration<PlacementSession>
{
    public void Configure(EntityTypeBuilder<PlacementSession> builder)
    {
        builder.ToTable("PlacementSessions");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.AssessmentNotes).HasMaxLength(1000);
        builder.Property(x => x.ReviewNotes).HasMaxLength(1000);
        builder.HasIndex(x => x.EnrollmentRequestId)
            .IsUnique().HasFilter("[Status] IN (1, 2, 4)");
        builder.HasIndex(x => new { x.TeacherId, x.StartAtUtc, x.EndAtUtc });
        builder.HasIndex(x => new { x.ClassroomId, x.StartAtUtc, x.EndAtUtc });
        builder.HasOne(x => x.EnrollmentRequest).WithMany()
            .HasForeignKey(x => x.EnrollmentRequestId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne(x => x.Teacher).WithMany()
            .HasForeignKey(x => x.TeacherId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne(x => x.Classroom).WithMany()
            .HasForeignKey(x => x.ClassroomId).OnDelete(DeleteBehavior.Restrict);
    }
}
