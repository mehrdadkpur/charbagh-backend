using Charbagh.Domain.Entities.Finance;
using Charbagh.Domain.Entities.Identity;

namespace Charbagh.Domain.Entities.Education.StudentEducation;

public sealed class LessonCardex : BaseEntity
{
    public Guid LessonSessionId { get; private set; }
    public LessonCardexStatus Status { get; private set; } = LessonCardexStatus.Open;
    public DateTime? CompletedAtUtc { get; private set; }
    public Guid? CompletedByUserId { get; private set; }
    public decimal? SessionFee { get; private set; }
    public Guid? InvoiceId { get; private set; }

    public LessonSession LessonSession { get; private set; } = null!;
    public User? CompletedByUser { get; private set; }
    public Invoice? Invoice { get; private set; }
    public ICollection<LessonCardexAudit> Audits { get; private set; } = new List<LessonCardexAudit>();

    private LessonCardex() { }

    private LessonCardex(Guid lessonSessionId) => LessonSessionId = lessonSessionId;

    public static LessonCardex Create(Guid lessonSessionId)
    {
        if (lessonSessionId == Guid.Empty)
            throw new ArgumentException("جلسه آموزشی الزامی است.", nameof(lessonSessionId));

        var cardex = new LessonCardex(lessonSessionId);
        cardex.MarkAsCreated();
        return cardex;
    }

    public void SetSessionFee(decimal sessionFee)
    {
        if (Status != LessonCardexStatus.Open)
            throw new InvalidOperationException("کارتکس تکمیل‌شده قابل ویرایش نیست.");
        if (sessionFee < 0)
            throw new ArgumentOutOfRangeException(nameof(sessionFee), "هزینه جلسه نمی‌تواند منفی باشد.");
        SessionFee = sessionFee;
        MarkAsUpdated();
    }

    public void Complete(Guid completedByUserId, decimal sessionFee)
    {
        if (Status != LessonCardexStatus.Open)
            throw new InvalidOperationException("فقط کارتکس باز قابل تکمیل است.");
        if (completedByUserId == Guid.Empty)
            throw new ArgumentException("ثبت‌کننده تکمیل کارتکس الزامی است.", nameof(completedByUserId));
        if (sessionFee < 0)
            throw new ArgumentOutOfRangeException(nameof(sessionFee), "هزینه جلسه نمی‌تواند منفی باشد.");

        Status = LessonCardexStatus.Completed;
        CompletedAtUtc = DateTime.UtcNow;
        CompletedByUserId = completedByUserId;
        SessionFee = sessionFee;
        MarkAsUpdated();
    }

    public void Reopen(Guid reopenedByUserId, string reason)
    {
        if (Status != LessonCardexStatus.Completed)
            throw new InvalidOperationException("فقط کارتکس تکمیل‌شده قابل بازگشایی است.");
        if (reopenedByUserId == Guid.Empty)
            throw new ArgumentException("کاربر بازگشایی‌کننده الزامی است.", nameof(reopenedByUserId));
        if (string.IsNullOrWhiteSpace(reason))
            throw new ArgumentException("ثبت دلیل بازگشایی الزامی است.", nameof(reason));
        if (reason.Trim().Length > 1000)
            throw new ArgumentOutOfRangeException(nameof(reason), "دلیل بازگشایی نمی‌تواند بیشتر از ۱۰۰۰ نویسه باشد.");
        if (InvoiceId.HasValue)
            throw new InvalidOperationException("کارتکسی که به فاکتور متصل شده است تا تعیین تکلیف مالی قابل بازگشایی نیست.");

        Status = LessonCardexStatus.Open;
        CompletedAtUtc = null;
        CompletedByUserId = null;
        MarkAsUpdated();
    }

    public void LinkInvoice(Guid invoiceId)
    {
        if (!SessionFee.HasValue)
            throw new InvalidOperationException("هزینه جلسه باید پیش از اتصال فاکتور ثبت شود.");
        if (invoiceId == Guid.Empty)
            throw new ArgumentException("فاکتور معتبر الزامی است.", nameof(invoiceId));
        if (InvoiceId.HasValue && InvoiceId.Value != invoiceId)
            throw new InvalidOperationException("برای هر کارتکس فقط یک فاکتور قابل اتصال است.");

        InvoiceId = invoiceId;
        MarkAsUpdated();
    }
}
