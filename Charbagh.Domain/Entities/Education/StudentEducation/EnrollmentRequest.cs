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

    public Student Student { get; private set; } = null!;
    public Instrument Instrument { get; private set; } = null!;
    public Teacher? Teacher { get; private set; }
    public LessonAssignment? LessonAssignment { get; private set; }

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
        if (Status != EnrollmentRequestStatus.Approved)
            throw new InvalidOperationException("Only approved enrollment requests can be linked to a lesson assignment.");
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
