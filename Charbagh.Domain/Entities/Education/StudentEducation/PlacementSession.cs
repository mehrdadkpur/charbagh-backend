using Charbagh.Domain.Entities.Branches;
using Charbagh.Domain.Entities.People;
using Charbagh.Domain.Enums;

namespace Charbagh.Domain.Entities.Education.StudentEducation;

public sealed class PlacementSession : BaseEntity
{
    public Guid EnrollmentRequestId { get; private set; }
    public Guid TeacherId { get; private set; }
    public Guid ClassroomId { get; private set; }
    public DateTime StartAtUtc { get; private set; }
    public DateTime EndAtUtc { get; private set; }
    public PlacementSessionStatus Status { get; private set; }
    public TeachingLevel? AssessedLevel { get; private set; }
    public string? AssessmentNotes { get; private set; }
    public string? ReviewNotes { get; private set; }
    public Guid ScheduledByUserId { get; private set; }
    public DateTime? AssessedAtUtc { get; private set; }
    public Guid? ReviewedByUserId { get; private set; }
    public DateTime? ReviewedAtUtc { get; private set; }

    public EnrollmentRequest EnrollmentRequest { get; private set; } = null!;
    public Teacher Teacher { get; private set; } = null!;
    public Classroom Classroom { get; private set; } = null!;

    private PlacementSession() { }

    private PlacementSession(Guid enrollmentRequestId, Guid teacherId, Guid classroomId,
        DateTime startAtUtc, DateTime endAtUtc, Guid scheduledByUserId)
    {
        EnrollmentRequestId = enrollmentRequestId;
        TeacherId = teacherId;
        ClassroomId = classroomId;
        StartAtUtc = DateTime.SpecifyKind(startAtUtc, DateTimeKind.Utc);
        EndAtUtc = DateTime.SpecifyKind(endAtUtc, DateTimeKind.Utc);
        ScheduledByUserId = scheduledByUserId;
        Status = PlacementSessionStatus.Scheduled;
        MarkAsCreated();
    }

    public static PlacementSession Schedule(Guid enrollmentRequestId, Guid teacherId, Guid classroomId,
        DateTime startAtUtc, DateTime endAtUtc, Guid scheduledByUserId)
    {
        if (enrollmentRequestId == Guid.Empty || teacherId == Guid.Empty ||
            classroomId == Guid.Empty || scheduledByUserId == Guid.Empty)
            throw new ArgumentException("Enrollment request, teacher, classroom and scheduler are required.");
        if (startAtUtc <= DateTime.UtcNow || endAtUtc <= startAtUtc)
            throw new ArgumentException("Placement session must have a valid future time range.");
        if ((endAtUtc - startAtUtc).TotalMinutes is < 15 or > 90)
            throw new ArgumentException("Placement session duration must be between 15 and 90 minutes.");
        return new PlacementSession(enrollmentRequestId, teacherId, classroomId,
            startAtUtc, endAtUtc, scheduledByUserId);
    }

    public void SubmitAssessment(TeachingLevel level, string? notes)
    {
        if (Status != PlacementSessionStatus.Scheduled)
            throw new InvalidOperationException("Only a scheduled placement session can receive an assessment.");
        if (!Enum.IsDefined(typeof(TeachingLevel), level))
            throw new ArgumentOutOfRangeException(nameof(level));
        if (StartAtUtc > DateTime.UtcNow)
            throw new InvalidOperationException("The placement session has not started yet.");
        if (notes?.Length > 1000)
            throw new ArgumentException("Assessment notes cannot exceed 1000 characters.", nameof(notes));

        AssessedLevel = level;
        AssessmentNotes = string.IsNullOrWhiteSpace(notes) ? null : notes.Trim();
        AssessedAtUtc = DateTime.UtcNow;
        Status = PlacementSessionStatus.AssessmentSubmitted;
        MarkAsUpdated();
    }

    public void ReviewAssessment(bool approved, string? reviewNotes, Guid reviewerId)
    {
        if (Status != PlacementSessionStatus.AssessmentSubmitted)
            throw new InvalidOperationException("Only a submitted placement assessment can be reviewed.");
        if (reviewerId == Guid.Empty)
            throw new ArgumentException("Reviewer is required.", nameof(reviewerId));
        if (reviewNotes?.Length > 1000)
            throw new ArgumentException("Review notes cannot exceed 1000 characters.", nameof(reviewNotes));

        ReviewNotes = string.IsNullOrWhiteSpace(reviewNotes) ? null : reviewNotes.Trim();
        ReviewedByUserId = reviewerId;
        ReviewedAtUtc = DateTime.UtcNow;
        Status = approved ? PlacementSessionStatus.Approved : PlacementSessionStatus.NeedsRevision;
        MarkAsUpdated();
    }

    public void Cancel()
    {
        if (Status is not (PlacementSessionStatus.Scheduled or PlacementSessionStatus.NeedsRevision))
            throw new InvalidOperationException("Only a scheduled or returned placement session can be cancelled.");
        Status = PlacementSessionStatus.Cancelled;
        MarkAsUpdated();
    }
}
