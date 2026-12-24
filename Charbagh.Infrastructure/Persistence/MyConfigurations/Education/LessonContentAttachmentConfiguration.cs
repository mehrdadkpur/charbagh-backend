using Charbagh.Domain.Entities.Education.StudentEducation;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Charbagh.Infrastructure.Persistence.Configurations.Education;

public sealed class LessonContentAttachmentConfiguration : IEntityTypeConfiguration<LessonContentAttachment>
{
    public void Configure(EntityTypeBuilder<LessonContentAttachment> builder)
    {
        builder.ToTable("LessonContentAttachments");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.StorageKey).HasMaxLength(180).IsRequired();
        builder.Property(x => x.OriginalFileName).HasMaxLength(255).IsRequired();
        builder.Property(x => x.ContentType).HasMaxLength(120).IsRequired();
        builder.HasIndex(x => x.StorageKey).IsUnique();
        builder.HasIndex(x => new { x.LessonContentId, x.UploadedAtUtc });
        builder.HasOne(x => x.LessonContent).WithMany(x => x.Attachments)
            .HasForeignKey(x => x.LessonContentId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne(x => x.UploadedByUser).WithMany()
            .HasForeignKey(x => x.UploadedByUserId).OnDelete(DeleteBehavior.Restrict);
    }
}
