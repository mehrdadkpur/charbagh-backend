namespace Charbagh.Domain.Entities.Finance;

public sealed class Expense : BaseEntity
{
    public Guid BranchId { get; private set; }
    public string Title { get; private set; } = null!;
    public ExpenseCategory Category { get; private set; }
    public decimal Amount { get; private set; }
    public DateTime ExpenseDate { get; private set; }
    public string? Description { get; private set; }
    public ExpenseStatus Status { get; private set; }

    public string? ReceiptStorageKey { get; private set; }
    public string? ReceiptOriginalName { get; private set; }
    public string? ReceiptContentType { get; private set; }
    public long? ReceiptSizeBytes { get; private set; }

    public Guid CreatedByUserId { get; private set; }
    public DateTime? SubmittedAt { get; private set; }
    public Guid? ApprovedByUserId { get; private set; }
    public DateTime? ApprovedAt { get; private set; }
    public string? RejectionReason { get; private set; }
    public Guid? RejectedByUserId { get; private set; }
    public DateTime? RejectedAt { get; private set; }
    public Guid? PaidByUserId { get; private set; }
    public DateTime? PaidAt { get; private set; }
    public Guid? RecurrenceId { get; private set; }
    public string? RecurrencePeriodKey { get; private set; }

    private Expense() { }

    public static Expense Create(
        Guid branchId,
        string title,
        ExpenseCategory category,
        decimal amount,
        DateTime expenseDate,
        Guid createdByUserId,
        string? description = null)
    {
        if (branchId == Guid.Empty || createdByUserId == Guid.Empty)
            throw new ArgumentException("Branch and creator are required.");
        Validate(title, category, amount);

        var expense = new Expense
        {
            Id = Guid.NewGuid(),
            BranchId = branchId,
            Title = title.Trim(),
            Category = category,
            Amount = amount,
            ExpenseDate = expenseDate.Date,
            Description = description?.Trim(),
            CreatedByUserId = createdByUserId,
            Status = ExpenseStatus.Draft
        };
        expense.MarkAsCreated();
        return expense;
    }

    public void UpdateDraft(
        string title,
        ExpenseCategory category,
        decimal amount,
        DateTime expenseDate,
        string? description)
    {
        if (Status is not (ExpenseStatus.Draft or ExpenseStatus.Rejected))
            throw new InvalidOperationException("Only draft or rejected expenses can be edited.");
        Validate(title, category, amount);
        Title = title.Trim();
        Category = category;
        Amount = amount;
        ExpenseDate = expenseDate.Date;
        Description = description?.Trim();
        RejectionReason = null;
        Status = ExpenseStatus.Draft;
        MarkAsUpdated();
    }

    public void SetReceipt(string storageKey, string originalName, string contentType, long sizeBytes)
    {
        if (Status is not (ExpenseStatus.Draft or ExpenseStatus.Rejected))
            throw new InvalidOperationException("Receipt can only be attached to a draft expense.");
        if (string.IsNullOrWhiteSpace(storageKey) || string.IsNullOrWhiteSpace(originalName) ||
            string.IsNullOrWhiteSpace(contentType) || sizeBytes <= 0)
            throw new ArgumentException("Receipt metadata is invalid.");
        ReceiptStorageKey = storageKey;
        ReceiptOriginalName = originalName;
        ReceiptContentType = contentType;
        ReceiptSizeBytes = sizeBytes;
        MarkAsUpdated();
    }

    public void Submit()
    {
        if (Status is not (ExpenseStatus.Draft or ExpenseStatus.Rejected))
            throw new InvalidOperationException("Only draft or rejected expenses can be submitted.");
        Status = ExpenseStatus.PendingApproval;
        SubmittedAt = DateTime.UtcNow;
        RejectionReason = null;
        MarkAsUpdated();
    }

    public void Approve(Guid approvedByUserId)
    {
        if (approvedByUserId == Guid.Empty)
            throw new ArgumentException("Approver is required.", nameof(approvedByUserId));
        if (Status != ExpenseStatus.PendingApproval)
            throw new InvalidOperationException("Only pending expenses can be approved.");
        if (CreatedByUserId == approvedByUserId)
            throw new InvalidOperationException("ثبت‌کننده هزینه نمی‌تواند هزینه خودش را تأیید کند.");
        Status = ExpenseStatus.Approved;
        ApprovedByUserId = approvedByUserId;
        ApprovedAt = DateTime.UtcNow;
        RejectionReason = null;
        MarkAsUpdated();
    }

    public void Reject(string reason, Guid rejectedByUserId)
    {
        if (Status != ExpenseStatus.PendingApproval)
            throw new InvalidOperationException("Only pending expenses can be rejected.");
        if (string.IsNullOrWhiteSpace(reason) || rejectedByUserId == Guid.Empty)
            throw new ArgumentException("دلیل رد و شناسه بررسی‌کننده الزامی است.");
        Status = ExpenseStatus.Rejected;
        RejectionReason = reason.Trim();
        RejectedByUserId = rejectedByUserId;
        RejectedAt = DateTime.UtcNow;
        ApprovedByUserId = null;
        ApprovedAt = null;
        MarkAsUpdated();
    }

    public void MarkAsPaid(Guid paidByUserId)
    {
        if (paidByUserId == Guid.Empty)
            throw new ArgumentException("Payer is required.", nameof(paidByUserId));
        if (Status != ExpenseStatus.Approved)
            throw new InvalidOperationException("Only approved expenses can be marked as paid.");
        Status = ExpenseStatus.Paid;
        PaidByUserId = paidByUserId;
        PaidAt = DateTime.UtcNow;
        MarkAsUpdated();
    }

    public void SetRecurrenceSource(Guid recurrenceId, string periodKey)
    {
        if (recurrenceId == Guid.Empty || string.IsNullOrWhiteSpace(periodKey) || periodKey.Length > 20)
            throw new ArgumentException("شناسه الگوی تکرار معتبر نیست.");
        if (RecurrenceId.HasValue)
            throw new InvalidOperationException("منبع تکرار هزینه قبلاً تعیین شده است.");
        RecurrenceId = recurrenceId;
        RecurrencePeriodKey = periodKey;
        MarkAsUpdated();
    }

    public void Cancel()
    {
        if (Status is ExpenseStatus.Paid or ExpenseStatus.Cancelled)
            throw new InvalidOperationException("Paid or cancelled expenses cannot be cancelled.");
        Status = ExpenseStatus.Cancelled;
        MarkAsUpdated();
    }

    private static void Validate(string title, ExpenseCategory category, decimal amount)
    {
        if (string.IsNullOrWhiteSpace(title) || title.Trim().Length > 200)
            throw new ArgumentException("Title is required and must be at most 200 characters.", nameof(title));
        if (!Enum.IsDefined(category))
            throw new ArgumentOutOfRangeException(nameof(category));
        if (amount <= 0 || amount > 9999999999999999.99m)
            throw new ArgumentOutOfRangeException(nameof(amount), "Amount must be greater than zero.");
    }
}
