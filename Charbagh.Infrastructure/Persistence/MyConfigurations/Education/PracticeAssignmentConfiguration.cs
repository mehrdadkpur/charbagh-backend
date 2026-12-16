using Charbagh.Domain.Entities.Education.StudentEducation;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Charbagh.Infrastructure.Persistence.Configurations.Education;

public sealed class PracticeAssignmentConfiguration : IEntityTypeConfiguration<PracticeAssignment>
{
    public void Configure(EntityTypeBuilder<PracticeAssignment> builder)
    {
        builder.ToTable("PracticeAssignments");

        builder.HasKey(x => x.Id);

        builder.HasOne(x => x.LessonSession)
            .WithMany(x => x.PracticeAssignments)
            .HasForeignKey(x => x.LessonSessionId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(x => x.BookItem)
            .WithMany(x => x.PracticeAssignments)
            .HasForeignKey(x => x.BookItemId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(x => x.BookItemId);

        builder.Property(x => x.SubmissionStatus)
            .HasDefaultValue(PracticeSubmissionStatus.NotSubmitted)
            .HasSentinel((PracticeSubmissionStatus)0);
        builder.Property(x => x.AttachmentKey).HasMaxLength(200);
        builder.Property(x => x.AttachmentOriginalName).HasMaxLength(255);
        builder.Property(x => x.AttachmentContentType).HasMaxLength(120);
    }
}