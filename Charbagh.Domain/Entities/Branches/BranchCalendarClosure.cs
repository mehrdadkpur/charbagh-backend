using Charbagh.Domain.Entities.Branches;
using Charbagh.Domain.Entities.Identity;

namespace Charbagh.Domain.Entities.Branches;

public sealed class BranchCalendarClosure : BaseEntity
{
    public Guid BranchId { get; private set; }
    public DateTime Date { get; private set; }
    public string Reason { get; private set; } = null!;
    public Guid CreatedByUserId { get; private set; }
    public bool IsActive { get; private set; }

    public Branch Branch { get; private set; } = null!;
    public User CreatedByUser { get; private set; } = null!;

    private BranchCalendarClosure() { }

    private BranchCalendarClosure(Guid branchId, DateTime date, string reason, Guid createdByUserId)
    {
        BranchId = branchId;
        Date = date.Date;
        Reason = reason.Trim();
        CreatedByUserId = createdByUserId;
        IsActive = true;
    }

    public static BranchCalendarClosure Create(Guid branchId, DateTime date, string reason, Guid createdByUserId)
    {
        if (branchId == Guid.Empty || createdByUserId == Guid.Empty)
            throw new ArgumentException("Branch and creator are required.");
        if (string.IsNullOrWhiteSpace(reason) || reason.Trim().Length > 300)
            throw new ArgumentException("A closure reason of up to 300 characters is required.");
        var closure = new BranchCalendarClosure(branchId, date, reason, createdByUserId);
        closure.MarkAsCreated();
        return closure;
    }

    public void Deactivate()
    {
        if (!IsActive) return;
        IsActive = false;
        MarkAsUpdated();
    }
}
