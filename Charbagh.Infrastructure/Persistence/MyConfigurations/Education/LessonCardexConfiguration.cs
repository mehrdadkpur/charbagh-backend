using Charbagh.Domain.Entities.Education.StudentEducation;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Charbagh.Infrastructure.Persistence.Configurations.Education;

public sealed class LessonCardexConfiguration : IEntityTypeConfiguration<LessonCardex>
{
    public void Configure(EntityTypeBuilder<LessonCardex> builder)
    {
        builder.ToTable("LessonCardexes");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Status).HasConversion<int>();
        builder.Property(x => x.SessionFee).HasPrecision(18, 2);

        builder.HasOne(x => x.LessonSession)
            .WithOne()
            .HasForeignKey<LessonCardex>(x => x.LessonSessionId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne(x => x.CompletedByUser)
            .WithMany()
            .HasForeignKey(x => x.CompletedByUserId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne(x => x.Invoice)
            .WithMany()
            .HasForeignKey(x => x.InvoiceId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(x => x.LessonSessionId).IsUnique();
        builder.HasIndex(x => x.InvoiceId).IsUnique().HasFilter("[InvoiceId] IS NOT NULL");
        builder.HasIndex(x => x.Status);
    }
}
