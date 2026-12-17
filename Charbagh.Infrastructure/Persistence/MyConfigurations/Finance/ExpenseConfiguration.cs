using Charbagh.Domain.Entities.Branches;
using Charbagh.Domain.Entities.Finance;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Charbagh.Infrastructure.Persistence.MyConfigurations.Finance;

public sealed class ExpenseConfiguration : IEntityTypeConfiguration<Expense>
{
    public void Configure(EntityTypeBuilder<Expense> builder)
    {
        builder.ToTable("Expenses");
        builder.HasKey(x => x.Id);

        builder.Property(x => x.Title).IsRequired().HasMaxLength(200);
        builder.Property(x => x.Category).IsRequired();
        builder.Property(x => x.Amount).IsRequired().HasPrecision(18, 2);
        builder.Property(x => x.ExpenseDate).IsRequired();
        builder.Property(x => x.Description).HasMaxLength(1000);
        builder.Property(x => x.Status).IsRequired();
        builder.Property(x => x.ReceiptStorageKey).HasMaxLength(260);
        builder.Property(x => x.ReceiptOriginalName).HasMaxLength(255);
        builder.Property(x => x.ReceiptContentType).HasMaxLength(100);
        builder.Property(x => x.ReceiptSizeBytes);
        builder.Property(x => x.CreatedByUserId).IsRequired();
        builder.Property(x => x.SubmittedAt);
        builder.Property(x => x.ApprovedByUserId);
        builder.Property(x => x.ApprovedAt);
        builder.Property(x => x.RejectionReason).HasMaxLength(500);
        builder.Property(x => x.RejectedByUserId);
        builder.Property(x => x.RejectedAt);
        builder.Property(x => x.PaidByUserId);
        builder.Property(x => x.PaidAt);
        builder.Property(x => x.RecurrencePeriodKey).HasMaxLength(20);

        builder.HasOne<Branch>()
            .WithMany()
            .HasForeignKey(x => x.BranchId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(x => x.BranchId);
        builder.HasIndex(x => new { x.BranchId, x.ExpenseDate });
        builder.HasIndex(x => new { x.BranchId, x.Status });
        builder.HasIndex(x => new { x.RecurrenceId, x.RecurrencePeriodKey }).IsUnique()
            .HasFilter("[RecurrenceId] IS NOT NULL AND [RecurrencePeriodKey] IS NOT NULL");
        builder.HasOne<ExpenseRecurrence>().WithMany().HasForeignKey(x => x.RecurrenceId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
