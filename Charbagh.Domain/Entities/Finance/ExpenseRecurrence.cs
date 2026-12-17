namespace Charbagh.Domain.Entities.Finance;

public sealed class ExpenseRecurrence : BaseEntity
{
    public Guid BranchId { get; private set; }
    public string Title { get; private set; } = null!;
    public ExpenseCategory Category { get; private set; }
    public decimal Amount { get; private set; }
    public ExpenseRecurrenceFrequency Frequency { get; private set; }
    public DateTime NextDueDate { get; private set; }
    public DateTime? EndDate { get; private set; }
    public string? Description { get; private set; }
    public bool IsActive { get; private set; }
    public Guid CreatedByUserId { get; private set; }
    public DateTime? LastGeneratedAt { get; private set; }

    private ExpenseRecurrence() { }

    public static ExpenseRecurrence Create(Guid branchId, string title, ExpenseCategory category,
        decimal amount, ExpenseRecurrenceFrequency frequency, DateTime firstDueDate,
        DateTime? endDate, string? description, Guid createdByUserId)
    {
        if (branchId == Guid.Empty || createdByUserId == Guid.Empty ||
            string.IsNullOrWhiteSpace(title) || title.Trim().Length > 200 ||
            !Enum.IsDefined(category) || !Enum.IsDefined(frequency) || amount <= 0 ||
            amount > 9999999999999999.99m || firstDueDate == default ||
            (endDate.HasValue && endDate.Value.Date < firstDueDate.Date))
            throw new ArgumentException("اطلاعات هزینه تکرارشونده معتبر نیست.");

        var item = new ExpenseRecurrence
        {
            Id = Guid.NewGuid(), BranchId = branchId, Title = title.Trim(),
            Category = category, Amount = amount, Frequency = frequency,
            NextDueDate = firstDueDate.Date, EndDate = endDate?.Date,
            Description = description?.Trim(), IsActive = true, CreatedByUserId = createdByUserId
        };
        item.MarkAsCreated();
        return item;
    }

    public void Advance()
    {
        if (!IsActive) throw new InvalidOperationException("این الگوی تکرار غیرفعال است.");
        LastGeneratedAt = DateTime.UtcNow;
        NextDueDate = Frequency switch
        {
            ExpenseRecurrenceFrequency.Monthly => NextDueDate.AddMonths(1),
            ExpenseRecurrenceFrequency.Quarterly => NextDueDate.AddMonths(3),
            ExpenseRecurrenceFrequency.Yearly => NextDueDate.AddYears(1),
            _ => throw new InvalidOperationException("تناوب تکرار نامعتبر است.")
        };
        if (EndDate.HasValue && NextDueDate > EndDate.Value)
            IsActive = false;
        MarkAsUpdated();
    }

    public void Deactivate()
    {
        IsActive = false;
        MarkAsUpdated();
    }
}
