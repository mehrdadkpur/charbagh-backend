using Charbagh.Domain.Entities.Education.StudentEducation;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Charbagh.Infrastructure.Persistence.MyConfigurations.Education;

public sealed class TeacherAvailabilitySlotConfiguration : IEntityTypeConfiguration<TeacherAvailabilitySlot>
{
    public void Configure(EntityTypeBuilder<TeacherAvailabilitySlot> builder)
    {
        builder.ToTable("TeacherAvailabilitySlots");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.StartAtUtc).IsRequired();
        builder.Property(x => x.EndAtUtc).IsRequired();
        builder.HasIndex(x => new { x.TeacherId, x.StartAtUtc, x.EndAtUtc }).IsUnique().HasFilter("[IsActive] = 1");
        builder.HasIndex(x => new { x.ClassroomId, x.StartAtUtc, x.EndAtUtc }).IsUnique().HasFilter("[IsActive] = 1");
        builder.HasIndex(x => x.BranchId);
        builder.HasIndex(x => x.LessonSessionId).IsUnique().HasFilter("[LessonSessionId] IS NOT NULL");
        builder.HasOne(x => x.Teacher).WithMany().HasForeignKey(x => x.TeacherId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne(x => x.Branch).WithMany().HasForeignKey(x => x.BranchId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne(x => x.Classroom).WithMany().HasForeignKey(x => x.ClassroomId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne(x => x.LessonAssignment).WithMany().HasForeignKey(x => x.LessonAssignmentId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne(x => x.LessonSession).WithMany().HasForeignKey(x => x.LessonSessionId).OnDelete(DeleteBehavior.Restrict);
    }
}
