using Charbagh.Domain.Entities.Branches;
using Charbagh.Domain.Entities.Education.EducationCatalog;
using Charbagh.Domain.Entities.People;
using Charbagh.Domain.Enums;

namespace Charbagh.Domain.Entities.Education.StudentEducation;

public sealed class EnrollmentRequest : BaseEntity
{
    public Guid StudentId { get; private set; }
    public Guid InstrumentId { get; private set; }
    public Guid? TeacherId { get; private set; }
    public string? ExperienceLevel { get; private set; }
    public string? PreferredSchedule { get; private set; }
    public string? Notes { get; private set; }
    public EnrollmentRequestStatus Status { get; private set; }
    public string? ReviewNotes { get; private set; }
    public DateTime? ReviewedAt { get; private set; }
    public Guid? ReviewedByUserId { get; private set; }
    public Guid? LessonAssignmentId { get; private set; }
    public DateTime? VisitStartAtUtc { get; private set; }
    public DateTime? VisitEndAtUtc { get; private set; }
    public Guid? VisitClassroomId { get; private set; }
    public DateTime? IntakeCompletedAt { get; private set; }

    public Student Student { get; private set; } = null!;
    public Instrument Instrument { get; private set; } = null!;
    public Teacher? Teacher { get; private set; }
    public LessonAssignment? LessonAssignment { get; private set; }
    public Classroom? VisitClassroom { get; private set; }

    private EnrollmentRequest() { }

    private EnrollmentRequest(Guid studentId, Guid instrumentId, Guid? teacherId,
        string? experienceLevel, string? preferredSchedule, string? notes)
    {
        StudentId = studentId;
        InstrumentId = instrumentId;
        TeacherId = teacherId;
        ExperienceLevel = Normalize(experienceLevel, 40);
        PreferredSchedule = Normalize(preferredSchedule, 300);
        Notes = Normalize(notes, 1000);
        Status = EnrollmentRequestStatus.Pending;
        MarkAsCreated();
    }

    public static EnrollmentRequest Create(Guid studentId, Guid instrumentId, Guid? teacherId,
        string? experienceLevel, string? preferredSchedule, string? notes)
    {
        if (studentId == Guid.Empty || instrumentId == Guid.Empty)
            throw new ArgumentException("Student and instrument are required.");
        if (teacherId == Guid.Empty)
            throw new ArgumentException("Teacher id is invalid.", nameof(teacherId));

        return new EnrollmentRequest(studentId, instrumentId, teacherId,
            experienceLevel, preferredSchedule, notes);
    }

    public void ScheduleInPersonVisit(DateTime startAtUtc, DateTime endAtUtc, Guid classroomId, Guid reviewerId)
    {
        if (Status is EnrollmentRequestStatus.Rejected or EnrollmentRequestStatus.ConvertedToAssignment ||
            (Status == EnrollmentRequestStatus.Approved && VisitStartAtUtc.HasValue))
            throw new InvalidOperationException("This request cannot be scheduled for an in-person visit in its current state.");
        if (startAtUtc <= DateTime.UtcNow || endAtUtc <= startAtUtc || classroomId == Guid.Empty || reviewerId == Guid.Empty)
            throw new ArgumentException("A future visit time, classroom and reviewer are required.");
        if ((endAtUtc - startAtUtc).TotalMinutes is < 15 or > 90)
            throw new ArgumentException("Visit duration must be between 15 and 90 minutes.");
        VisitStartAtUtc = DateTime.SpecifyKind(startAtUtc, DateTimeKind.Utc);
        VisitEndAtUtc = DateTime.SpecifyKind(endAtUtc, DateTimeKind.Utc);
        VisitClassroomId = classroomId;
        IntakeCompletedAt = null;
        Status = EnrollmentRequestStatus.Approved;
        ReviewNotes = "زمان مراجعه حضوری تعیین شد.";
        ReviewedAt = DateTime.UtcNow;
        ReviewedByUserId = reviewerId;
        MarkAsUpdated();
    }

    public void CompleteInPersonIntake()
    {
        if (Status != EnrollmentRequestStatus.Approved || !VisitStartAtUtc.HasValue || !VisitEndAtUtc.HasValue)
            throw new InvalidOperationException("Only an approved request with a scheduled visit can complete intake.");
        if (VisitStartAtUtc.Value > DateTime.UtcNow)
            throw new InvalidOperationException("The scheduled visit has not started yet.");
        if (IntakeCompletedAt.HasValue)
            throw new InvalidOperationException("In-person intake has already been completed.");
        IntakeCompletedAt = DateTime.UtcNow;
        MarkAsUpdated();
    }

    public void Review(EnrollmentRequestStatus status, string? reviewNotes, Guid reviewerId)
    {
        if (Status is EnrollmentRequestStatus.Approved or EnrollmentRequestStatus.Rejected or EnrollmentRequestStatus.ConvertedToAssignment)
            throw new InvalidOperationException("This request has already been finalized.");
        if (status is not (EnrollmentRequestStatus.Reviewing or EnrollmentRequestStatus.Approved
            or EnrollmentRequestStatus.Rejected or EnrollmentRequestStatus.NeedsRevision))
            throw new ArgumentOutOfRangeException(nameof(status));

        Status = status;
        ReviewNotes = Normalize(reviewNotes, 1000);
        ReviewedAt = DateTime.UtcNow;
        ReviewedByUserId = reviewerId;
        MarkAsUpdated();
    }

    public void ReviseApplicantDetails(string? experienceLevel, string? preferredSchedule, string? notes)
    {
        if (Status != EnrollmentRequestStatus.NeedsRevision)
            throw new InvalidOperationException("Only requests marked as needing revision can be updated by the applicant.");

        ExperienceLevel = Normalize(experienceLevel, 40);
        PreferredSchedule = Normalize(preferredSchedule, 300);
        Notes = Normalize(notes, 1000);
        Status = EnrollmentRequestStatus.Pending;
        ReviewNotes = null;
        ReviewedAt = null;
        ReviewedByUserId = null;
        MarkAsUpdated();
    }

    public void LinkLessonAssignment(Guid lessonAssignmentId)
    {
        if (lessonAssignmentId == Guid.Empty)
            throw new ArgumentException("Lesson assignment id is invalid.", nameof(lessonAssignmentId));
        if (Status != EnrollmentRequestStatus.Approved || !IntakeCompletedAt.HasValue)
            throw new InvalidOperationException("Only approved requests with completed in-person intake can be linked to a lesson assignment.");
        if (LessonAssignmentId.HasValue)
            throw new InvalidOperationException("This enrollment request already has a lesson assignment.");

        LessonAssignmentId = lessonAssignmentId;
        Status = EnrollmentRequestStatus.ConvertedToAssignment;
        MarkAsUpdated();
    }

    private static string? Normalize(string? value, int maxLength)
    {
        var normalized = string.IsNullOrWhiteSpace(value) ? null : value.Trim();
        if (normalized?.Length > maxLength)
            throw new ArgumentException($"Text cannot exceed {maxLength} characters.");
        return normalized;
    }
}
