using Charbagh.Domain.Entities.Branches;
using Charbagh.Domain.Entities.People;

namespace Charbagh.Domain.Entities.Education.StudentEducation;

public sealed class TeacherAvailabilitySlot : BaseEntity
{
    public Guid TeacherId { get; private set; }
    public Guid BranchId { get; private set; }
    public Guid ClassroomId { get; private set; }
    public DateTime StartAtUtc { get; private set; }
    public DateTime EndAtUtc { get; private set; }
    public bool IsBooked { get; private set; }
    public bool IsActive { get; private set; }
    public Guid? LessonAssignmentId { get; private set; }
    public Guid? LessonSessionId { get; private set; }

    public Teacher Teacher { get; private set; } = null!;
    public Branch Branch { get; private set; } = null!;
    public Classroom Classroom { get; private set; } = null!;
    public LessonAssignment? LessonAssignment { get; private set; }
    public LessonSession? LessonSession { get; private set; }

    private TeacherAvailabilitySlot() { }

    private TeacherAvailabilitySlot(Guid teacherId, Guid branchId, Guid classroomId, DateTime startAtUtc, DateTime endAtUtc)
    {
        TeacherId = teacherId;
        BranchId = branchId;
        ClassroomId = classroomId;
        StartAtUtc = DateTime.SpecifyKind(startAtUtc, DateTimeKind.Utc);
        EndAtUtc = DateTime.SpecifyKind(endAtUtc, DateTimeKind.Utc);
        IsBooked = false;
        IsActive = true;
    }

    public static TeacherAvailabilitySlot Create(Guid teacherId, Guid branchId, Guid classroomId, DateTime startAtUtc, DateTime endAtUtc)
    {
        if (teacherId == Guid.Empty || branchId == Guid.Empty || classroomId == Guid.Empty)
            throw new ArgumentException("Teacher, branch and classroom are required.");
        if (startAtUtc <= DateTime.UtcNow || endAtUtc <= startAtUtc)
            throw new ArgumentException("Availability must be a future time range with a positive duration.");
        if ((endAtUtc - startAtUtc).TotalMinutes > 240)
            throw new ArgumentException("An availability slot cannot exceed four hours.");
        var slot = new TeacherAvailabilitySlot(teacherId, branchId, classroomId, startAtUtc, endAtUtc);
        slot.MarkAsCreated();
        return slot;
    }

    public void Reserve(Guid assignmentId, Guid lessonSessionId)
    {
        if (!IsActive || IsBooked)
            throw new InvalidOperationException("This availability slot is no longer available.");
        if (assignmentId == Guid.Empty || lessonSessionId == Guid.Empty)
            throw new ArgumentException("Assignment and lesson session are required.");
        IsBooked = true;
        LessonAssignmentId = assignmentId;
        LessonSessionId = lessonSessionId;
        MarkAsUpdated();
    }

    public void Release(Guid assignmentId, Guid lessonSessionId)
    {
        if (!IsBooked || LessonAssignmentId != assignmentId || LessonSessionId != lessonSessionId)
            throw new InvalidOperationException("This slot is not reserved by the specified first lesson.");
        IsBooked = false;
        LessonAssignmentId = null;
        LessonSessionId = null;
        MarkAsUpdated();
    }

    public void Deactivate()
    {
        if (IsBooked)
            throw new InvalidOperationException("A booked availability slot cannot be deactivated.");
        if (!IsActive) return;
        IsActive = false;
        MarkAsUpdated();
    }
}
