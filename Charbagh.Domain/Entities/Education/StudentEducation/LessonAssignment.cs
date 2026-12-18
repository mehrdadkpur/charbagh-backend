using Charbagh.Domain.Entities.Education.EducationCatalog;
using Charbagh.Domain.Entities.People;

namespace Charbagh.Domain.Entities.Education.StudentEducation;

public sealed class LessonAssignment : BaseEntity
{
    public Guid StudentId { get; private set; }

    public Guid BookId { get; private set; }

    public Guid TeacherId { get; private set; }

    public Guid InstrumentId { get; private set; }

    public DateOnly StartDate { get; private set; }

    public DateOnly? EndDate { get; private set; }

    public LessonAssignmentStatus Status { get; private set; }

    public decimal SessionFee { get; private set; }

    public PaymentPlanType PaymentPlan { get; private set; }

    public int? PackageSessionCount { get; private set; }

    public string? Notes { get; private set; }

    public bool IsActive =>
        Status == LessonAssignmentStatus.Active;


    // Navigation Properties

    public Student Student { get; private set; } = null!;

    public Teacher Teacher { get; private set; } = null!;

    public Instrument Instrument { get; private set; } = null!;

    public Book Book { get; private set; } = null!;

    public ICollection<LessonSession> LessonSessions { get; private set; } = new List<LessonSession>();
    public ICollection<TeachingPlan> TeachingPlans { get; private set; } = new List<TeachingPlan>();

    private LessonAssignment()
    {
    }


    private LessonAssignment(
        Guid studentId,
        Guid bookId,
        Guid teacherId,
        Guid instrumentId,
        DateOnly startDate,
        decimal sessionFee,
        PaymentPlanType paymentPlan,
        string? notes,
        int? packageSessionCount)
    {
        StudentId = studentId;

        BookId = bookId;

        TeacherId = teacherId;

        InstrumentId = instrumentId;

        StartDate = startDate;

        SessionFee = sessionFee;

        PaymentPlan = paymentPlan;

        PackageSessionCount = packageSessionCount;

        Notes = notes?.Trim();

        Status = LessonAssignmentStatus.PendingTeacherApproval;
    }


    public static LessonAssignment Create(
        Guid studentId,
        Guid bookId,
        Guid teacherId,
        Guid instrumentId,
        DateOnly startDate,
        decimal sessionFee,
        PaymentPlanType paymentPlan,
        string? notes,
        int? packageSessionCount = null)
    {
        ValidateIds(studentId, bookId, teacherId, instrumentId);

        if (!Enum.IsDefined(typeof(PaymentPlanType), paymentPlan))
            throw new ArgumentOutOfRangeException(nameof(paymentPlan), "Payment plan is invalid.");

        ValidatePackageSessionCount(paymentPlan, packageSessionCount);

        if (sessionFee < 0)
        {
            throw new ArgumentException(
                "Session fee cannot be negative.",
                nameof(sessionFee));
        }

        var lessonAssignment = new LessonAssignment(
            studentId,
            bookId,
            teacherId,
            instrumentId,
            startDate,
            sessionFee,
            paymentPlan,
            notes,
            packageSessionCount);

        lessonAssignment.MarkAsCreated();

        return lessonAssignment;
    }


    public void Update(
        Guid teacherId,
        Guid bookId,
        decimal sessionFee,
        PaymentPlanType paymentPlan,
        string? notes,
        int? packageSessionCount = null)
    {
        if (Status is not (LessonAssignmentStatus.Active or LessonAssignmentStatus.Suspended))
            throw new InvalidOperationException("Assignment details cannot be edited during the acceptance, pricing, payment or first-session stages.");

        if (!Enum.IsDefined(typeof(PaymentPlanType), paymentPlan))
        {
            throw new ArgumentOutOfRangeException(nameof(paymentPlan), "Payment plan is invalid.");
        }

        ValidatePackageSessionCount(paymentPlan, packageSessionCount);

        if (teacherId == Guid.Empty)
        {
            throw new ArgumentException(
                "Teacher is required.",
                nameof(teacherId));
        }

        if (bookId == Guid.Empty)
        {
            throw new ArgumentException(
                "Book is required.",
                nameof(bookId));
        }

        if (sessionFee < 0)
        {
            throw new ArgumentException(
                "Session fee cannot be negative.",
                nameof(sessionFee));
        }

        TeacherId = teacherId;

        BookId = bookId;

        SessionFee = sessionFee;

        PaymentPlan = paymentPlan;

        PackageSessionCount = packageSessionCount;

        Notes = notes?.Trim();

        MarkAsUpdated();
    }


    private static void ValidatePackageSessionCount(PaymentPlanType paymentPlan, int? packageSessionCount)
    {
        if (paymentPlan == PaymentPlanType.Package)
        {
            if (!packageSessionCount.HasValue || packageSessionCount.Value <= 0)
                throw new ArgumentException("Package session count must be greater than zero for package payment plans.", nameof(packageSessionCount));
        }
        else if (packageSessionCount.HasValue)
        {
            throw new ArgumentException("Package session count is only valid for package payment plans.", nameof(packageSessionCount));
        }
    }

    public void MarkTeacherApproved()
    {
        if (Status != LessonAssignmentStatus.PendingTeacherApproval)
            throw new InvalidOperationException("Only assignments awaiting teacher approval can be accepted.");
        Status = LessonAssignmentStatus.AwaitingPricing;
        MarkAsUpdated();
    }

    public void ConfigureInitialPricing(decimal sessionFee, PaymentPlanType paymentPlan, int? packageSessionCount)
    {
        if (Status != LessonAssignmentStatus.AwaitingPricing)
            throw new InvalidOperationException("Pricing can only be configured after teacher approval.");
        if (sessionFee <= 0)
            throw new ArgumentOutOfRangeException(nameof(sessionFee), "Session fee must be greater than zero.");
        if (!Enum.IsDefined(typeof(PaymentPlanType), paymentPlan))
            throw new ArgumentOutOfRangeException(nameof(paymentPlan));
        ValidatePackageSessionCount(paymentPlan, packageSessionCount);
        SessionFee = sessionFee;
        PaymentPlan = paymentPlan;
        PackageSessionCount = packageSessionCount;
        Status = LessonAssignmentStatus.AwaitingInitialPayment;
        MarkAsUpdated();
    }

    public void MarkInitialPaymentConfirmed()
    {
        if (Status != LessonAssignmentStatus.AwaitingInitialPayment)
            throw new InvalidOperationException("The assignment is not awaiting its initial payment.");
        Status = LessonAssignmentStatus.AwaitingFirstSession;
        MarkAsUpdated();
    }

    public void ActivateAfterFirstSession()
    {
        if (Status != LessonAssignmentStatus.AwaitingFirstSession)
            throw new InvalidOperationException("Only an assignment with a paid first session can be activated.");
        Status = LessonAssignmentStatus.Active;
        MarkAsUpdated();
    }

    public void Expire(DateOnly endDate)
    {
        if (Status is not (LessonAssignmentStatus.PendingTeacherApproval or LessonAssignmentStatus.AwaitingPricing or LessonAssignmentStatus.AwaitingInitialPayment))
            throw new InvalidOperationException("Only an unstarted assignment can expire.");
        if (endDate < StartDate)
            throw new ArgumentException("End date cannot be earlier than start date.", nameof(endDate));
        EndDate = endDate;
        Status = LessonAssignmentStatus.Expired;
        MarkAsUpdated();
    }

    public void Suspend()
    {
        if (Status != LessonAssignmentStatus.Active)
        {
            throw new InvalidOperationException(
                "Only active lesson assignments can be suspended.");
        }

        Status = LessonAssignmentStatus.Suspended;

        MarkAsUpdated();
    }


    public void Resume()
    {
        if (Status != LessonAssignmentStatus.Suspended)
        {
            throw new InvalidOperationException(
                "Only suspended lesson assignments can be resumed.");
        }

        Status = LessonAssignmentStatus.Active;

        MarkAsUpdated();
    }


    public void Complete(DateOnly endDate)
    {
        if (Status != LessonAssignmentStatus.Active)
        {
            throw new InvalidOperationException(
                "Only active lesson assignments can be completed.");
        }

        if (endDate < StartDate)
        {
            throw new ArgumentException(
                "End date cannot be earlier than start date.",
                nameof(endDate));
        }

        EndDate = endDate;

        Status = LessonAssignmentStatus.Completed;

        MarkAsUpdated();
    }


    public void Cancel(DateOnly endDate)
    {
        if (Status == LessonAssignmentStatus.Completed)
        {
            throw new InvalidOperationException(
                "Completed lesson assignment cannot be cancelled.");
        }

        if (endDate < StartDate)
        {
            throw new ArgumentException(
                "End date cannot be earlier than start date.",
                nameof(endDate));
        }

        EndDate = endDate;

        Status = LessonAssignmentStatus.Cancelled;

        MarkAsUpdated();
    }


    private static void ValidateIds(
        Guid studentId,
        Guid bookId,
        Guid teacherId,
        Guid instrumentId)
    {
        if (studentId == Guid.Empty)
            throw new ArgumentException(
                "Student is required.",
                nameof(studentId));

        if (bookId == Guid.Empty)
            throw new ArgumentException(
                "Book is required.",
                nameof(bookId));

        if (teacherId == Guid.Empty)
            throw new ArgumentException(
                "Teacher is required.",
                nameof(teacherId));

        if (instrumentId == Guid.Empty)
            throw new ArgumentException(
                "Instrument is required.",
                nameof(instrumentId));
    }
}