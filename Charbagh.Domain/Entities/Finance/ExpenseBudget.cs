namespace Charbagh.Domain.Entities.Finance;

public sealed class ExpenseBudget : BaseEntity
{
    public Guid BranchId { get; private set; }
    public ExpenseCategory Category { get; private set; }
    public int Year { get; private set; }
    public int Month { get; private set; }
    public decimal LimitAmount { get; private set; }

    private ExpenseBudget() { }

    public static ExpenseBudget Create(Guid branchId, ExpenseCategory category, int year, int month, decimal limitAmount)
    {
        Validate(branchId, category, year, month, limitAmount);
        var item = new ExpenseBudget
        {
            Id = Guid.NewGuid(), BranchId = branchId, Category = category,
            Year = year, Month = month, LimitAmount = limitAmount
        };
        item.MarkAsCreated();
        return item;
    }

    public void ChangeLimit(decimal limitAmount)
    {
        if (limitAmount <= 0 || limitAmount > 9999999999999999.99m)
            throw new ArgumentOutOfRangeException(nameof(limitAmount));
        LimitAmount = limitAmount;
        MarkAsUpdated();
    }

    private static void Validate(Guid branchId, ExpenseCategory category, int year, int month, decimal amount)
    {
        if (branchId == Guid.Empty || !Enum.IsDefined(category) || year < 1400 || year > 1600 ||
            month < 1 || month > 12 || amount <= 0 || amount > 9999999999999999.99m)
            throw new ArgumentException("اطلاعات بودجه معتبر نیست.");
    }
}
