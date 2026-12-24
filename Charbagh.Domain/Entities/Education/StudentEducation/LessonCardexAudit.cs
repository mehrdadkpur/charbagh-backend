using Charbagh.Domain.Entities.Identity;

namespace Charbagh.Domain.Entities.Education.StudentEducation;

public sealed class LessonCardexAudit : BaseEntity
{
    public Guid LessonCardexId { get; private set; }
    public string Action { get; private set; } = null!;
    public string? Reason { get; private set; }
    public Guid PerformedByUserId { get; private set; }
    public DateTime OccurredAtUtc { get; private set; }

    public LessonCardex LessonCardex { get; private set; } = null!;
    public User PerformedByUser { get; private set; } = null!;

    private LessonCardexAudit() { }

    private LessonCardexAudit(Guid lessonCardexId, string action, string? reason, Guid performedByUserId)
    {
        LessonCardexId = lessonCardexId;
        Action = action;
        Reason = reason;
        PerformedByUserId = performedByUserId;
        OccurredAtUtc = DateTime.UtcNow;
    }

    public static LessonCardexAudit Create(Guid lessonCardexId, string action, string? reason, Guid performedByUserId)
    {
        if (lessonCardexId == Guid.Empty || performedByUserId == Guid.Empty)
            throw new ArgumentException("کارتکس و کاربر ثبت‌کننده رویداد الزامی هستند.");
        if (string.IsNullOrWhiteSpace(action))
            throw new ArgumentException("نوع رویداد الزامی است.", nameof(action));
        if (action.Trim().Length > 40)
            throw new ArgumentOutOfRangeException(nameof(action), "نوع رویداد نمی‌تواند بیشتر از ۴۰ نویسه باشد.");
        if (reason?.Trim().Length > 1000)
            throw new ArgumentOutOfRangeException(nameof(reason), "دلیل رویداد نمی‌تواند بیشتر از ۱۰۰۰ نویسه باشد.");

        var audit = new LessonCardexAudit(lessonCardexId, action.Trim(), reason?.Trim(), performedByUserId);
        audit.MarkAsCreated();
        return audit;
    }
}
