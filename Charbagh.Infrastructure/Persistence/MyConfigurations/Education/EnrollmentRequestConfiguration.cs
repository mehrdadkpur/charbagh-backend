using Charbagh.Domain.Entities.Education.StudentEducation;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Charbagh.Infrastructure.Persistence.MyConfigurations.Education;

public sealed class EnrollmentRequestConfiguration : IEntityTypeConfiguration<EnrollmentRequest>
{
    public void Configure(EntityTypeBuilder<EnrollmentRequest> builder)
    {
        builder.ToTable("EnrollmentRequests");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.ExperienceLevel).HasMaxLength(40);
        builder.Property(x => x.PreferredSchedule).HasMaxLength(300);
        builder.Property(x => x.Notes).HasMaxLength(1000);
        builder.Property(x => x.ReviewNotes).HasMaxLength(1000);
        builder.HasIndex(x => x.VisitClassroomId);
        builder.HasOne(x => x.VisitClassroom).WithMany().HasForeignKey(x => x.VisitClassroomId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(x => x.LessonAssignmentId).IsUnique().HasFilter("[LessonAssignmentId] IS NOT NULL");

        builder.HasOne(x => x.LessonAssignment).WithOne()
            .HasForeignKey<EnrollmentRequest>(x => x.LessonAssignmentId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(x => new { x.StudentId, x.InstrumentId })
            .IsUnique()
            .HasFilter("[Status] IN (1, 2, 3, 5)");

        builder.HasOne(x => x.Student).WithMany()
            .HasForeignKey(x => x.StudentId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne(x => x.Instrument).WithMany()
            .HasForeignKey(x => x.InstrumentId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne(x => x.Teacher).WithMany()
            .HasForeignKey(x => x.TeacherId).OnDelete(DeleteBehavior.Restrict);
    }
}
