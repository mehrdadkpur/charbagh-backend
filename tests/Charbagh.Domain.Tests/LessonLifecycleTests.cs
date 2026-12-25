using Charbagh.Domain.Entities.Education.StudentEducation;
using Xunit;

namespace Charbagh.Domain.Tests;

public sealed class LessonLifecycleTests
{
    private static readonly Guid AssignmentId = Guid.NewGuid();
    private static readonly Guid TeacherId = Guid.NewGuid();
    private static readonly Guid BranchId = Guid.NewGuid();
    private static readonly Guid ClassroomId = Guid.NewGuid();
    private static readonly Guid UserId = Guid.NewGuid();

    [Fact]
    public void LessonSession_CompletesOnce_AndCannotBeChangedAfterward()
    {
        var session = LessonSession.Create(
            AssignmentId, DateTime.Today, TimeSpan.FromHours(10),
            TimeSpan.FromHours(11), 60, "scheduled");

        session.Complete();

        Assert.Equal(LessonSessionStatus.Completed, session.Status);
        Assert.Throws<InvalidOperationException>(() => session.Complete());
        Assert.Throws<InvalidOperationException>(() => session.Cancel());
        Assert.Throws<InvalidOperationException>(() => session.Update(
            DateTime.Today.AddDays(1), TimeSpan.FromHours(10),
            TimeSpan.FromHours(11), 60, "late edit"));
    }

    [Theory]
    [InlineData(false, LessonSessionStatus.Cancelled)]
    [InlineData(true, LessonSessionStatus.StudentAbsent)]
    public void CancelledOrAbsentSession_CannotBeCompleted(bool absent, LessonSessionStatus expected)
    {
        var session = LessonSession.Create(
            AssignmentId, DateTime.Today, TimeSpan.FromHours(10),
            TimeSpan.FromHours(11), 60, null);

        if (absent) session.StudentAbsent();
        else session.Cancel();

        Assert.Equal(expected, session.Status);
        Assert.Throws<InvalidOperationException>(() => session.Complete());
    }

    [Fact]
    public void LessonSession_RejectsInvalidTimeRangeAndDuration()
    {
        Assert.Throws<ArgumentException>(() => LessonSession.Create(
            AssignmentId, DateTime.Today, TimeSpan.FromHours(11),
            TimeSpan.FromHours(10), 60, null));
        Assert.Throws<ArgumentException>(() => LessonSession.Create(
            AssignmentId, DateTime.Today, TimeSpan.FromHours(10),
            TimeSpan.FromHours(11), 0, null));
        Assert.Throws<ArgumentException>(() => LessonSession.Create(
            Guid.Empty, DateTime.Today, TimeSpan.FromHours(10),
            TimeSpan.FromHours(11), 60, null));
    }

    [Fact]
    public void AvailabilitySlot_ReserveAndReleaseAreBoundToSameLesson()
    {
        var slot = CreateFutureSlot();
        var sessionId = Guid.NewGuid();

        slot.Reserve(AssignmentId, sessionId);

        Assert.True(slot.IsBooked);
        Assert.Throws<InvalidOperationException>(() => slot.Reserve(AssignmentId, Guid.NewGuid()));
        Assert.Throws<InvalidOperationException>(() => slot.Release(Guid.NewGuid(), sessionId));

        slot.Release(AssignmentId, sessionId);

        Assert.False(slot.IsBooked);
        Assert.Throws<InvalidOperationException>(() => slot.Release(AssignmentId, sessionId));
    }

    [Fact]
    public void AvailabilitySlot_CannotBeReservedAfterDeactivation()
    {
        var slot = CreateFutureSlot();
        slot.Deactivate();

        Assert.False(slot.IsActive);
        Assert.Throws<InvalidOperationException>(() => slot.Reserve(AssignmentId, Guid.NewGuid()));
    }

    [Fact]
    public void AvailabilitySlot_CannotBeDeactivatedWhileBooked()
    {
        var slot = CreateFutureSlot();
        slot.Reserve(AssignmentId, Guid.NewGuid());

        Assert.Throws<InvalidOperationException>(() => slot.Deactivate());
    }

    [Fact]
    public void Attendance_RejectsCheckoutBeforeCheckin()
    {
        var sessionId = Guid.NewGuid();
        var checkIn = DateTime.UtcNow;
        Assert.Throws<ArgumentException>(() => Attendance.Create(
            sessionId, AttendanceStatus.Present, checkIn,
            checkIn.AddMinutes(-1), null, null, UserId));
    }

    [Fact]
    public void Attendance_AbsentRecordClearsActualTimes()
    {
        var attendance = Attendance.Create(
            Guid.NewGuid(), AttendanceStatus.Present,
            DateTime.UtcNow, DateTime.UtcNow.AddMinutes(45),
            null, null, UserId);

        attendance.Record(
            AttendanceStatus.Absent, DateTime.UtcNow,
            DateTime.UtcNow.AddMinutes(45), "عدم حضور", null, UserId);

        Assert.Equal(AttendanceStatus.Absent, attendance.Status);
        Assert.Null(attendance.CheckInAt);
        Assert.Null(attendance.CheckOutAt);
    }

    [Fact]
    public void Attendance_RejectsInvalidRecorder()
    {
        var attendance = Attendance.Create(
            Guid.NewGuid(), AttendanceStatus.Present,
            null, null, null, null, UserId);

        Assert.Throws<ArgumentException>(() => attendance.Record(
            AttendanceStatus.Present, null, null, null, null, Guid.Empty));
    }

    [Fact]
    public void Cardex_CompletionLocksEditing_AndCanBeReopenedWithReasonBeforeInvoice()
    {
        var cardex = LessonCardex.Create(Guid.NewGuid());
        cardex.SetSessionFee(250_000m);
        cardex.Complete(UserId, 250_000m);

        Assert.Equal(LessonCardexStatus.Completed, cardex.Status);
        Assert.Throws<InvalidOperationException>(() => cardex.SetSessionFee(300_000m));
        Assert.Throws<InvalidOperationException>(() => cardex.Reopen(UserId, "  "));

        cardex.Reopen(UserId, "اصلاح ارزیابی جلسه");

        Assert.Equal(LessonCardexStatus.Open, cardex.Status);
        Assert.Null(cardex.CompletedAtUtc);
        Assert.Null(cardex.CompletedByUserId);
    }

    [Fact]
    public void Cardex_CannotBeReopenedAfterInvoiceIsLinked()
    {
        var cardex = LessonCardex.Create(Guid.NewGuid());
        cardex.SetSessionFee(250_000m);
        cardex.LinkInvoice(Guid.NewGuid());

        Assert.Throws<InvalidOperationException>(() => cardex.Reopen(UserId, "اصلاح با مجوز"));
    }

    [Fact]
    public void Cardex_CannotReplaceLinkedInvoice()
    {
        var cardex = LessonCardex.Create(Guid.NewGuid());
        cardex.SetSessionFee(250_000m);
        cardex.LinkInvoice(Guid.NewGuid());

        Assert.Throws<InvalidOperationException>(() => cardex.LinkInvoice(Guid.NewGuid()));
    }

    private static TeacherAvailabilitySlot CreateFutureSlot()
    {
        var start = DateTime.UtcNow.AddDays(2);
        return TeacherAvailabilitySlot.Create(
            TeacherId, BranchId, ClassroomId, start, start.AddHours(1));
    }
}
