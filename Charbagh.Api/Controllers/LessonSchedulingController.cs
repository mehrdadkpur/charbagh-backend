using System.Data;
using Charbagh.Application.Abstractions.Security;
using Charbagh.Domain.Entities.Education.StudentEducation;
using Charbagh.Domain.Entities.Branches;
using Charbagh.Domain.Entities.Identity;
using Charbagh.Domain.Enums;
using Charbagh.Infrastructure.Persistence.Context;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Charbagh.Api.Controllers;

[ApiController]
[Authorize]
[Route("api/[controller]")]
public sealed class LessonSchedulingController : ControllerBase
{
    private readonly CharbaghDbContext _context;
    private readonly ICurrentUser _currentUser;
    private readonly ICurrentBranch _currentBranch;

    public LessonSchedulingController(CharbaghDbContext context, ICurrentUser currentUser, ICurrentBranch currentBranch)
    {
        _context = context;
        _currentUser = currentUser;
        _currentBranch = currentBranch;
    }

    [HttpGet("queue")]
    public async Task<IActionResult> GetQueue(CancellationToken cancellationToken)
    {
        if (!await IsEducationManagerAsync(cancellationToken)) return Forbid();

        var assignments = await _context.LessonAssignments.AsNoTracking()
            .Where(x => (x.Status == LessonAssignmentStatus.AwaitingFirstSession || x.Status == LessonAssignmentStatus.Active) &&
                x.Student.User.UserBranches.Any(b => b.BranchId == _currentBranch.BranchId && b.IsActive && b.Branch.IsActive) &&
                x.Teacher.User.UserBranches.Any(b => b.BranchId == _currentBranch.BranchId && b.IsActive && b.Branch.IsActive) &&
                x.Teacher.Status == TeacherStatus.Active)
            .OrderBy(x => x.Student.User.LastName).ThenBy(x => x.Student.User.FirstName)
            .Select(x => new
            {
                x.Id,
                x.StudentId,
                StudentName = x.Student.User.FirstName + " " + x.Student.User.LastName,
                StudentCode = x.Student.StudentCode,
                x.TeacherId,
                TeacherName = x.Teacher.User.FirstName + " " + x.Teacher.User.LastName,
                x.InstrumentId,
                InstrumentName = x.Instrument.Name,
                BookTitle = x.Book.Title,
                Status = (int)x.Status,
                x.SessionFee,
                LastSession = x.LessonSessions
                    .OrderByDescending(s => s.SessionDate).ThenByDescending(s => s.StartTime)
                    .Select(s => new
                    {
                        s.Id,
                        SessionDate = s.SessionDate,
                        Status = (int)s.Status,
                        InvoicePaid = _context.LessonCardexes
                            .Where(c => c.LessonSessionId == s.Id && c.InvoiceId.HasValue)
                            .Any(c => c.Invoice != null && c.Invoice.Status == InvoiceStatus.Paid)
                    }).FirstOrDefault()
            })
            .ToListAsync(cancellationToken);

        var queue = new List<object>();
        foreach (var item in assignments)
        {
            var canSchedule = await _context.TeacherInstruments.AnyAsync(x =>
                x.TeacherId == item.TeacherId && x.InstrumentId == item.InstrumentId && x.IsActive,
                cancellationToken);
            string? blockedReason = canSchedule ? null : "تخصص این ساز برای مدرس غیرفعال شده است.";

            if (canSchedule)
            {
                var hasScheduledSession = await _context.LessonSessions.AnyAsync(x =>
                    x.LessonAssignmentId == item.Id && x.Status == LessonSessionStatus.Scheduled, cancellationToken);
                if (hasScheduledSession)
                {
                    canSchedule = false;
                    blockedReason = "برای این تخصیص جلسه برنامه‌ریزی‌شده وجود دارد.";
                }
                else if (item.Status == (int)LessonAssignmentStatus.AwaitingFirstSession)
                {
                    var marker = "CB-INITIAL-ASSIGNMENT:" + item.Id.ToString("D");
                    canSchedule = await _context.Invoices.AnyAsync(x =>
                        x.StudentId == item.StudentId && x.Description != null &&
                        x.Description.Contains(marker) && x.Status == InvoiceStatus.Paid, cancellationToken);
                    if (!canSchedule) blockedReason = "فاکتور جلسه اول هنوز تسویه نشده است.";
                }
                else if (item.Status == (int)LessonAssignmentStatus.Active)
                {
                    var lastCompleted = await _context.LessonSessions
                        .Where(x => x.LessonAssignmentId == item.Id && x.Status == LessonSessionStatus.Completed)
                        .OrderByDescending(x => x.SessionDate).ThenByDescending(x => x.StartTime)
                        .Select(x => new
                        {
                            InvoicePaid = _context.LessonCardexes
                                .Where(cardex => cardex.LessonSessionId == x.Id && cardex.InvoiceId.HasValue)
                                .Any(cardex => cardex.Invoice != null && cardex.Invoice.Status == InvoiceStatus.Paid)
                        }).FirstOrDefaultAsync(cancellationToken);
                    if (lastCompleted is not null && !lastCompleted.InvoicePaid)
                    {
                        canSchedule = false;
                        blockedReason = "فاکتور جلسه قبلی هنوز تسویه نشده است.";
                    }
                }
            }

            queue.Add(new
            {
                item.Id, item.StudentId, item.StudentName, item.StudentCode,
                item.TeacherId, item.TeacherName, item.InstrumentId, item.InstrumentName,
                item.BookTitle, item.Status, item.SessionFee, item.LastSession,
                CanSchedule = canSchedule, BlockedReason = blockedReason
            });
        }

        return Ok(queue);
    }

    [HttpGet("calendar")]
    public async Task<IActionResult> GetCalendar([FromQuery] DateTime? fromUtc, [FromQuery] DateTime? toUtc, CancellationToken cancellationToken)
    {
        if (!await IsEducationManagerAsync(cancellationToken)) return Forbid();

        var from = DateTime.SpecifyKind(fromUtc ?? DateTime.UtcNow.Date.AddDays(-60), DateTimeKind.Utc);
        var to = DateTime.SpecifyKind(toUtc ?? DateTime.UtcNow.Date.AddDays(60), DateTimeKind.Utc);
        if (to <= from || (to - from).TotalDays > 120)
            return BadRequest(new { message = "بازه تقویم معتبر نیست؛ حداکثر بازه قابل دریافت ۱۲۰ روز است." });

        var localFrom = ToTehranLocal(from);
        var localTo = ToTehranLocal(to);

        var lessons = await _context.LessonSessions.AsNoTracking()
            .Where(x => x.SessionDate >= localFrom.Date && x.SessionDate < localTo.Date.AddDays(1) &&
                x.LessonAssignment.Student.User.UserBranches.Any(b => b.BranchId == _currentBranch.BranchId && b.IsActive && b.Branch.IsActive) &&
                x.LessonAssignment.Teacher.User.UserBranches.Any(b => b.BranchId == _currentBranch.BranchId && b.IsActive && b.Branch.IsActive))
            .OrderBy(x => x.SessionDate).ThenBy(x => x.StartTime)
            .Select(x => new
            {
                x.Id, x.SessionDate, x.StartTime, x.EndTime, x.DurationMinutes,
                Status = (int)x.Status,
                StudentId = x.LessonAssignment.StudentId,
                StudentName = x.LessonAssignment.Student.User.FirstName + " " + x.LessonAssignment.Student.User.LastName,
                TeacherId = x.LessonAssignment.TeacherId,
                TeacherName = x.LessonAssignment.Teacher.User.FirstName + " " + x.LessonAssignment.Teacher.User.LastName,
                InstrumentId = x.LessonAssignment.InstrumentId,
                InstrumentName = x.LessonAssignment.Instrument.Name,
                ClassroomId = x.ClassroomId,
                ClassroomName = x.Classroom == null ? null : x.Classroom.Name,
                AttendanceStatus = x.Attendance == null ? (int?)null : (int?)x.Attendance.Status,
                CardexStatus = _context.LessonCardexes
                    .Where(cardex => cardex.LessonSessionId == x.Id)
                    .Select(cardex => (int?)cardex.Status)
                    .FirstOrDefault(),
                AuditHistory = _context.LessonCardexAudits
                    .Where(audit => audit.LessonCardex.LessonSessionId == x.Id)
                    .OrderByDescending(audit => audit.OccurredAtUtc)
                    .Take(5)
                    .Select(audit => new
                    {
                        audit.Action,
                        audit.Reason,
                        audit.OccurredAtUtc,
                        PerformedBy = audit.PerformedByUser.FirstName + " " + audit.PerformedByUser.LastName
                    }).ToList()
            }).ToListAsync(cancellationToken);

        var placements = await _context.PlacementSessions.AsNoTracking()
            .Where(x => x.StartAtUtc >= from && x.StartAtUtc < to &&
                x.EnrollmentRequest.Student.User.UserBranches.Any(b => b.BranchId == _currentBranch.BranchId && b.IsActive && b.Branch.IsActive) &&
                x.Teacher.User.UserBranches.Any(b => b.BranchId == _currentBranch.BranchId && b.IsActive && b.Branch.IsActive))
            .OrderBy(x => x.StartAtUtc)
            .Select(x => new
            {
                x.Id, x.StartAtUtc, x.EndAtUtc, Status = (int)x.Status,
                StudentId = x.EnrollmentRequest.StudentId,
                StudentName = x.EnrollmentRequest.Student.User.FirstName + " " + x.EnrollmentRequest.Student.User.LastName,
                TeacherId = x.TeacherId,
                TeacherName = x.Teacher.User.FirstName + " " + x.Teacher.User.LastName,
                InstrumentId = x.EnrollmentRequest.InstrumentId,
                InstrumentName = x.EnrollmentRequest.Instrument.Name,
                ClassroomId = x.ClassroomId,
                ClassroomName = x.Classroom.Name
            }).ToListAsync(cancellationToken);

        var visits = await _context.EnrollmentRequests.AsNoTracking()
            .Where(x => x.Status == EnrollmentRequestStatus.Approved && !x.IntakeCompletedAt.HasValue &&
                x.VisitStartAtUtc.HasValue && x.VisitEndAtUtc.HasValue &&
                x.VisitStartAtUtc >= from && x.VisitStartAtUtc < to &&
                x.Student.User.UserBranches.Any(b => b.BranchId == _currentBranch.BranchId && b.IsActive && b.Branch.IsActive))
            .OrderBy(x => x.VisitStartAtUtc)
            .Select(x => new
            {
                x.Id,
                StudentId = x.StudentId,
                StudentName = x.Student.User.FirstName + " " + x.Student.User.LastName,
                TeacherId = x.TeacherId,
                TeacherName = x.Teacher == null ? null : x.Teacher.User.FirstName + " " + x.Teacher.User.LastName,
                InstrumentId = x.InstrumentId,
                InstrumentName = x.Instrument.Name,
                StartAtUtc = x.VisitStartAtUtc!.Value,
                EndAtUtc = x.VisitEndAtUtc!.Value,
                ClassroomId = x.VisitClassroomId,
                ClassroomName = x.VisitClassroom == null ? null : x.VisitClassroom.Name
            }).ToListAsync(cancellationToken);

        var availability = await _context.TeacherAvailabilitySlots.AsNoTracking()
            .Where(x => x.BranchId == _currentBranch.BranchId &&
                x.StartAtUtc >= from && x.StartAtUtc < to &&
                x.Teacher.User.UserBranches.Any(b => b.BranchId == _currentBranch.BranchId && b.IsActive && b.Branch.IsActive))
            .OrderBy(x => x.StartAtUtc)
            .Select(x => new
            {
                x.Id, x.TeacherId, TeacherName = x.Teacher.User.FirstName + " " + x.Teacher.User.LastName,
                x.StartAtUtc, x.EndAtUtc,
                IsActive = x.IsActive && !_context.BranchCalendarClosures.Any(c => c.BranchId == x.BranchId && c.IsActive && x.StartAtUtc >= c.Date.AddMinutes(-210) && x.StartAtUtc < c.Date.AddDays(1).AddMinutes(-210)),
                IsBooked = x.IsBooked,
                HasPlacementConflict = _context.PlacementSessions.Any(p =>
                    (p.TeacherId == x.TeacherId || p.ClassroomId == x.ClassroomId) &&
                    p.Status != PlacementSessionStatus.Cancelled && p.Status != PlacementSessionStatus.NoShow &&
                    p.StartAtUtc < x.EndAtUtc && p.EndAtUtc > x.StartAtUtc),
                HasIntakeVisitConflict = _context.EnrollmentRequests.Any(visit =>
                    (visit.VisitClassroomId == x.ClassroomId || visit.TeacherId == x.TeacherId) &&
                    visit.Status == EnrollmentRequestStatus.Approved && !visit.IntakeCompletedAt.HasValue &&
                    visit.VisitStartAtUtc < x.EndAtUtc && visit.VisitEndAtUtc > x.StartAtUtc),
                x.ClassroomId,
                ClassroomName = x.Classroom.Name, ClassroomCapacity = x.Classroom.Capacity
            }).ToListAsync(cancellationToken);

        var closures = await _context.BranchCalendarClosures.AsNoTracking()
            .Where(x => x.BranchId == _currentBranch.BranchId && x.IsActive && x.Date >= localFrom.Date && x.Date < localTo.Date.AddDays(1))
            .OrderBy(x => x.Date)
            .Select(x => new { x.Id, x.Date, x.Reason })
            .ToListAsync(cancellationToken);

        return Ok(new { lessons, placements, visits, availability, closures });
    }

    [HttpPost("closures")]
    public async Task<IActionResult> CreateClosure([FromBody] CreateCalendarClosureRequest request, CancellationToken cancellationToken)
    {
        if (!await IsEducationManagerAsync(cancellationToken)) return Forbid();
        if (string.IsNullOrWhiteSpace(request.Reason) || request.Reason.Trim().Length > 300)
            return BadRequest(new { message = "علت تعطیلی الزامی و حداکثر ۳۰۰ نویسه است." });

        var localDate = DateTime.SpecifyKind(request.Date.Date, DateTimeKind.Unspecified);
        var tehranToday = ToTehranLocal(DateTime.UtcNow).Date;
        if (localDate < tehranToday)
            return BadRequest(new { message = "ثبت تعطیلی برای تاریخ گذشته مجاز نیست." });

        var startUtc = ToTehranUtc(localDate);
        var endUtc = ToTehranUtc(localDate.AddDays(1));
        await using var transaction = await _context.Database.BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken);
        var alreadyClosed = await _context.BranchCalendarClosures.AnyAsync(x =>
            x.BranchId == _currentBranch.BranchId && x.Date == localDate && x.IsActive, cancellationToken);
        if (alreadyClosed) return Conflict(new { message = "این روز قبلاً در تقویم شعبه مسدود شده است." });

        var hasLessons = await _context.LessonSessions.AnyAsync(x =>
            x.SessionDate >= localDate && x.SessionDate < localDate.AddDays(1) &&
            x.Status != LessonSessionStatus.Cancelled &&
            x.LessonAssignment.Student.User.UserBranches.Any(b => b.BranchId == _currentBranch.BranchId && b.IsActive && b.Branch.IsActive), cancellationToken);
        var hasPlacements = await _context.PlacementSessions.AnyAsync(x =>
            x.StartAtUtc < endUtc && x.EndAtUtc > startUtc &&
            x.Status != PlacementSessionStatus.Cancelled && x.Status != PlacementSessionStatus.NoShow &&
            x.EnrollmentRequest.Student.User.UserBranches.Any(b => b.BranchId == _currentBranch.BranchId && b.IsActive && b.Branch.IsActive), cancellationToken);
        var hasVisits = await _context.EnrollmentRequests.AnyAsync(x =>
            x.Status == EnrollmentRequestStatus.Approved &&
            x.VisitStartAtUtc < endUtc && x.VisitEndAtUtc > startUtc &&
            x.Student.User.UserBranches.Any(b => b.BranchId == _currentBranch.BranchId && b.IsActive && b.Branch.IsActive), cancellationToken);
        if (hasLessons || hasPlacements || hasVisits)
            return Conflict(new { message = "برای این روز کلاس، تعیین سطح یا مراجعه حضوری برنامه‌ریزی شده است؛ ابتدا برنامه‌های موجود را تعیین تکلیف کنید." });

        var hasBookedSlots = await _context.TeacherAvailabilitySlots.AnyAsync(x =>
            x.BranchId == _currentBranch.BranchId && x.IsActive && x.IsBooked &&
            x.StartAtUtc < endUtc && x.EndAtUtc > startUtc, cancellationToken);
        if (hasBookedSlots)
            return Conflict(new { message = "این روز دارای بازه رزروشده است و ابتدا باید برنامه آن جلسه تعیین تکلیف شود." });

        var closure = BranchCalendarClosure.Create(_currentBranch.BranchId, localDate, request.Reason, _currentUser.UserId);
        _context.BranchCalendarClosures.Add(closure);
        await _context.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return CreatedAtAction(nameof(GetCalendar), new { }, new { closure.Id, closure.Date, closure.Reason });
    }

    [HttpDelete("closures/{id:guid}")]
    public async Task<IActionResult> DeactivateClosure(Guid id, CancellationToken cancellationToken)
    {
        if (!await IsEducationManagerAsync(cancellationToken)) return Forbid();
        var closure = await _context.BranchCalendarClosures.FirstOrDefaultAsync(x =>
            x.Id == id && x.BranchId == _currentBranch.BranchId && x.IsActive, cancellationToken);
        if (closure is null) return NotFound();
        closure.Deactivate();
        await _context.SaveChangesAsync(cancellationToken);
        return NoContent();
    }

    [HttpPost]
    public async Task<IActionResult> Schedule([FromBody] ScheduleLessonRequest request, CancellationToken cancellationToken)
    {
        if (!await IsEducationManagerAsync(cancellationToken)) return Forbid();
        if (request.AssignmentId == Guid.Empty || request.AvailabilitySlotId == Guid.Empty)
            return BadRequest(new { message = "تخصیص آموزشی و بازه زمانی معتبر الزامی است." });

        await using var transaction = await _context.Database.BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken);

        var assignment = await _context.LessonAssignments
            .Include(x => x.Student).ThenInclude(x => x.User)
            .Include(x => x.Teacher).ThenInclude(x => x.User)
            .Include(x => x.Instrument)
            .FirstOrDefaultAsync(x => x.Id == request.AssignmentId &&
                (x.Status == LessonAssignmentStatus.AwaitingFirstSession || x.Status == LessonAssignmentStatus.Active) &&
                x.Student.User.UserBranches.Any(b => b.BranchId == _currentBranch.BranchId && b.IsActive && b.Branch.IsActive) &&
                x.Teacher.User.UserBranches.Any(b => b.BranchId == _currentBranch.BranchId && b.IsActive && b.Branch.IsActive),
                cancellationToken);
        if (assignment is null) return NotFound(new { message = "تخصیص فعال و متعلق به شعبه جاری پیدا نشد." });
        if (assignment.Teacher.Status != TeacherStatus.Active)
            return Conflict(new { message = "مدرس این تخصیص فعال نیست." });
        var teacherSupportsInstrument = await _context.TeacherInstruments.AnyAsync(x =>
            x.TeacherId == assignment.TeacherId && x.InstrumentId == assignment.InstrumentId && x.IsActive,
            cancellationToken);
        if (!teacherSupportsInstrument)
            return Conflict(new { message = "تخصص فعال این ساز برای مدرس ثبت نشده است." });

        var hasScheduledSession = await _context.LessonSessions.AnyAsync(x =>
            x.LessonAssignmentId == assignment.Id && x.Status == LessonSessionStatus.Scheduled, cancellationToken);
        if (hasScheduledSession)
            return Conflict(new { message = "برای این تخصیص جلسه برنامه‌ریزی‌شده دیگری وجود دارد." });

        if (assignment.Status == LessonAssignmentStatus.AwaitingFirstSession)
        {
            var marker = "CB-INITIAL-ASSIGNMENT:" + assignment.Id.ToString("D");
            var paid = await _context.Invoices.AnyAsync(x => x.StudentId == assignment.StudentId &&
                x.Description != null && x.Description.Contains(marker) && x.Status == InvoiceStatus.Paid, cancellationToken);
            if (!paid) return Conflict(new { message = "تا تسویه فاکتور جلسه اول، امکان زمان‌بندی وجود ندارد." });
        }
        else
        {
            var lastCompleted = await _context.LessonSessions
                .Where(x => x.LessonAssignmentId == assignment.Id && x.Status == LessonSessionStatus.Completed)
                .OrderByDescending(x => x.SessionDate).ThenByDescending(x => x.StartTime)
                .Select(x => new { x.Id })
                .FirstOrDefaultAsync(cancellationToken);
            if (lastCompleted is not null)
            {
                var previousInvoicePaid = await _context.LessonCardexes.AnyAsync(cardex =>
                    cardex.LessonSessionId == lastCompleted.Id && cardex.InvoiceId.HasValue &&
                    cardex.Invoice != null && cardex.Invoice.Status == InvoiceStatus.Paid, cancellationToken);
                if (!previousInvoicePaid)
                    return Conflict(new { message = "ابتدا باید فاکتور جلسه قبلی تسویه شود." });
            }
        }

        var slot = await _context.TeacherAvailabilitySlots
            .FirstOrDefaultAsync(x => x.Id == request.AvailabilitySlotId &&
                x.TeacherId == assignment.TeacherId && x.BranchId == _currentBranch.BranchId &&
                x.IsActive && !x.IsBooked && x.StartAtUtc > DateTime.UtcNow &&
                x.Teacher.Status == TeacherStatus.Active && x.Classroom.IsActive &&
                x.Classroom.BranchId == _currentBranch.BranchId, cancellationToken);
        if (slot is null)
            return Conflict(new { message = "این بازه دیگر آزاد نیست یا به مدرس این تخصیص تعلق ندارد." });

        var localStart = ToTehranLocal(slot.StartAtUtc);
        var localEnd = ToTehranLocal(slot.EndAtUtc);
        var isClosedDay = await _context.BranchCalendarClosures.AnyAsync(x =>
            x.BranchId == _currentBranch.BranchId && x.IsActive && x.Date == localStart.Date, cancellationToken);
        if (isClosedDay)
            return Conflict(new { message = "این روز در تقویم شعبه تعطیل یا مسدود شده است." });
        var overlap = await _context.LessonSessions.AnyAsync(x =>
            (x.LessonAssignment.TeacherId == assignment.TeacherId || x.LessonAssignment.StudentId == assignment.StudentId || x.ClassroomId == slot.ClassroomId) &&
            x.Status == LessonSessionStatus.Scheduled &&
            x.SessionDate >= localStart.Date && x.SessionDate < localStart.Date.AddDays(1) &&
            x.StartTime.HasValue && x.EndTime.HasValue &&
            x.StartTime.Value < localEnd.TimeOfDay && x.EndTime.Value > localStart.TimeOfDay,
            cancellationToken);
        var visitOverlap = await _context.EnrollmentRequests.AnyAsync(x =>
            (x.VisitClassroomId == slot.ClassroomId || x.StudentId == assignment.StudentId || x.TeacherId == assignment.TeacherId) &&
            x.Status == EnrollmentRequestStatus.Approved && !x.IntakeCompletedAt.HasValue &&
            x.VisitStartAtUtc < slot.EndAtUtc && x.VisitEndAtUtc > slot.StartAtUtc,
            cancellationToken);
        var placementOverlap = await _context.PlacementSessions.AnyAsync(x =>
            (x.TeacherId == assignment.TeacherId || x.EnrollmentRequest.StudentId == assignment.StudentId || x.ClassroomId == slot.ClassroomId) &&
            x.Status != PlacementSessionStatus.Cancelled && x.Status != PlacementSessionStatus.NoShow &&
            x.StartAtUtc < slot.EndAtUtc && x.EndAtUtc > slot.StartAtUtc,
            cancellationToken);
        if (overlap || visitOverlap || placementOverlap)
            return Conflict(new { message = "این بازه با برنامه مدرس، هنرجو، اتاق، مراجعه حضوری یا جلسه تعیین سطح تداخل دارد." });

        if (assignment.SessionFee <= 0)
            return Conflict(new { message = "هزینه هر جلسه برای این تخصیص تعیین نشده است." });

        var session = LessonSession.Create(
            assignment.Id, localStart.Date, localStart.TimeOfDay, localEnd.TimeOfDay,
            (int)(slot.EndAtUtc - slot.StartAtUtc).TotalMinutes,
            "زمان‌بندی توسط مسئول آموزش");
        session.AssignClassroom(slot.ClassroomId);
        slot.Reserve(assignment.Id, session.Id);
        _context.LessonSessions.Add(session);
        _context.LessonCardexes.Add(LessonCardex.Create(session.Id));

        var recipients = await _context.Students
            .Where(x => x.Id == assignment.StudentId)
            .Select(x => new
            {
                StudentUserId = x.UserId,
                ParentUserIds = x.StudentParents
                    .Where(link => link.Parent.Status == ParentStatus.Active)
                    .Select(link => link.Parent.UserId).ToList()
            })
            .FirstAsync(cancellationToken);

        var recipientIds = recipients.ParentUserIds
            .Append(recipients.StudentUserId)
            .Append(assignment.Teacher.UserId)
            .Where(id => id != Guid.Empty).Distinct();

        var dateText = localStart.ToString("yyyy/MM/dd");
        var timeText = localStart.ToString("HH:mm") + " تا " + localEnd.ToString("HH:mm");
        foreach (var recipientId in recipientIds)
        {
            var isTeacher = recipientId == assignment.Teacher.UserId;
            _context.UserNotifications.Add(UserNotification.Create(
                recipientId,
                "LessonScheduled",
                "جلسه آموزشی زمان‌بندی شد",
                $"جلسه {assignment.Instrument.Name} در تاریخ {dateText} و ساعت {timeText} برنامه‌ریزی شد.",
                isTeacher ? "/teacher/schedule" : "/profile"));
        }

        await _context.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        return CreatedAtAction(nameof(GetQueue), new { }, new
        {
            session.Id, session.LessonAssignmentId, session.SessionDate,
            session.StartTime, session.EndTime, session.DurationMinutes,
            session.ClassroomId, AvailabilitySlotId = slot.Id
        });
    }

    [HttpPost("{sessionId:guid}/reschedule")]
    public async Task<IActionResult> Reschedule(Guid sessionId, [FromBody] RescheduleLessonRequest request, CancellationToken cancellationToken)
    {
        if (!await IsEducationManagerAsync(cancellationToken)) return Forbid();
        if (request.AvailabilitySlotId == Guid.Empty)
            return BadRequest(new { message = "بازه زمانی جدید معتبر الزامی است." });
        if (string.IsNullOrWhiteSpace(request.Reason) || request.Reason.Trim().Length > 500)
            return BadRequest(new { message = "دلیل تغییر زمان الزامی و حداکثر ۵۰۰ نویسه است." });

        await using var transaction = await _context.Database.BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken);
        var session = await _context.LessonSessions
            .Include(x => x.LessonAssignment).ThenInclude(x => x.Student).ThenInclude(x => x.User)
            .Include(x => x.LessonAssignment).ThenInclude(x => x.Teacher).ThenInclude(x => x.User)
            .Include(x => x.LessonAssignment).ThenInclude(x => x.Instrument)
            .Include(x => x.Attendance)
            .FirstOrDefaultAsync(x => x.Id == sessionId &&
                x.LessonAssignment.Student.User.UserBranches.Any(b => b.BranchId == _currentBranch.BranchId && b.IsActive && b.Branch.IsActive) &&
                x.LessonAssignment.Teacher.User.UserBranches.Any(b => b.BranchId == _currentBranch.BranchId && b.IsActive && b.Branch.IsActive),
                cancellationToken);
        if (session is null) return NotFound(new { message = "جلسه متعلق به شعبه جاری پیدا نشد." });
        if (session.Status != LessonSessionStatus.Scheduled)
            return Conflict(new { message = "فقط کلاس برنامه‌ریزی‌شده‌ای که هنوز شروع نشده قابل تغییر زمان است." });
        var nowInTehran = ToTehranLocal(DateTime.UtcNow);
        if (!session.StartTime.HasValue ||
            session.SessionDate.Date.Add(session.StartTime.Value) <= nowInTehran ||
            session.Attendance?.CheckInAt.HasValue == true)
            return Conflict(new { message = "کلاسی که زمان شروع آن فرا رسیده، در گذشته قرار دارد یا حضور آن ثبت شده است قابل جابه‌جایی نیست." });

        var assignment = session.LessonAssignment;
        if (assignment.Teacher.Status != TeacherStatus.Active)
            return Conflict(new { message = "مدرس این تخصیص فعال نیست." });
        var oldSlot = await _context.TeacherAvailabilitySlots
            .FirstOrDefaultAsync(x => x.LessonSessionId == session.Id && x.IsBooked &&
                x.LessonAssignmentId == assignment.Id, cancellationToken);
        // Older scheduled sessions may predate availability-slot linkage. In that case
        // allow the move, while never releasing an unrelated slot.
        var newSlot = await _context.TeacherAvailabilitySlots
            .FirstOrDefaultAsync(x => x.Id == request.AvailabilitySlotId &&
                x.TeacherId == assignment.TeacherId && x.BranchId == _currentBranch.BranchId &&
                x.IsActive && !x.IsBooked && x.StartAtUtc > DateTime.UtcNow &&
                x.Teacher.Status == TeacherStatus.Active && x.Classroom.IsActive &&
                x.Classroom.BranchId == _currentBranch.BranchId, cancellationToken);
        if (newSlot is null)
            return Conflict(new { message = "بازه جدید دیگر آزاد نیست یا به مدرس و شعبه این کلاس تعلق ندارد." });

        var localStart = ToTehranLocal(newSlot.StartAtUtc);
        var localEnd = ToTehranLocal(newSlot.EndAtUtc);
        if (await _context.BranchCalendarClosures.AnyAsync(x =>
            x.BranchId == _currentBranch.BranchId && x.IsActive && x.Date == localStart.Date, cancellationToken))
            return Conflict(new { message = "روز انتخاب‌شده در تقویم شعبه تعطیل یا مسدود است." });

        var overlap = await _context.LessonSessions.AnyAsync(x =>
            x.Id != session.Id &&
            (x.LessonAssignment.TeacherId == assignment.TeacherId ||
             x.LessonAssignment.StudentId == assignment.StudentId ||
             x.ClassroomId == newSlot.ClassroomId) &&
            x.Status == LessonSessionStatus.Scheduled &&
            x.SessionDate >= localStart.Date && x.SessionDate < localStart.Date.AddDays(1) &&
            x.StartTime.HasValue && x.EndTime.HasValue &&
            x.StartTime.Value < localEnd.TimeOfDay && x.EndTime.Value > localStart.TimeOfDay,
            cancellationToken);
        var visitOverlap = await _context.EnrollmentRequests.AnyAsync(x =>
            (x.VisitClassroomId == newSlot.ClassroomId || x.StudentId == assignment.StudentId || x.TeacherId == assignment.TeacherId) &&
            x.Status == EnrollmentRequestStatus.Approved && !x.IntakeCompletedAt.HasValue &&
            x.VisitStartAtUtc < newSlot.EndAtUtc && x.VisitEndAtUtc > newSlot.StartAtUtc,
            cancellationToken);
        var placementOverlap = await _context.PlacementSessions.AnyAsync(x =>
            (x.TeacherId == assignment.TeacherId ||
             x.EnrollmentRequest.StudentId == assignment.StudentId ||
             x.ClassroomId == newSlot.ClassroomId) &&
            x.Status != PlacementSessionStatus.Cancelled && x.Status != PlacementSessionStatus.NoShow &&
            x.StartAtUtc < newSlot.EndAtUtc && x.EndAtUtc > newSlot.StartAtUtc,
            cancellationToken);
        if (overlap || visitOverlap || placementOverlap)
            return Conflict(new { message = "زمان جدید با برنامه مدرس، هنرجو، اتاق، مراجعه حضوری یا تعیین سطح تداخل دارد." });

        if (assignment.Status == LessonAssignmentStatus.Active)
        {
            var lastCompleted = await _context.LessonSessions
                .Where(x => x.LessonAssignmentId == assignment.Id && x.Status == LessonSessionStatus.Completed)
                .OrderByDescending(x => x.SessionDate).ThenByDescending(x => x.StartTime)
                .Select(x => new { x.Id }).FirstOrDefaultAsync(cancellationToken);
            if (lastCompleted is not null && !await _context.LessonCardexes.AnyAsync(cardex =>
                cardex.LessonSessionId == lastCompleted.Id && cardex.InvoiceId.HasValue &&
                cardex.Invoice != null && cardex.Invoice.Status == InvoiceStatus.Paid, cancellationToken))
                return Conflict(new { message = "فاکتور آخرین جلسه برگزارشده هنوز تسویه نشده است؛ ابتدا وضعیت مالی را تعیین تکلیف کنید." });
        }

        var oldDateText = session.SessionDate.ToString("yyyy/MM/dd");
        var oldTimeText = (session.StartTime?.ToString(@"hh\:mm") ?? "—") + " تا " + (session.EndTime?.ToString(@"hh\:mm") ?? "—");
        var newDateText = localStart.ToString("yyyy/MM/dd");
        var newTimeText = localStart.ToString("HH:mm") + " تا " + localEnd.ToString("HH:mm");
        var auditCardex = await _context.LessonCardexes.FirstOrDefaultAsync(x => x.LessonSessionId == session.Id, cancellationToken);
        if (auditCardex is null)
        {
            auditCardex = LessonCardex.Create(session.Id);
            _context.LessonCardexes.Add(auditCardex);
        }

        if (oldSlot is not null)
            oldSlot.Release(assignment.Id, session.Id);
        newSlot.Reserve(assignment.Id, session.Id);
        session.Update(localStart.Date, localStart.TimeOfDay, localEnd.TimeOfDay,
            (int)(newSlot.EndAtUtc - newSlot.StartAtUtc).TotalMinutes, "تغییر زمان توسط مسئول آموزش");
        session.AssignClassroom(newSlot.ClassroomId);
        _context.LessonCardexAudits.Add(LessonCardexAudit.Create(
            auditCardex.Id, "Rescheduled",
            $"از {oldDateText} ساعت {oldTimeText} به {newDateText} ساعت {newTimeText} منتقل شد. دلیل: {request.Reason.Trim()}",
            _currentUser.UserId));

        var recipients = await _context.Students.Where(x => x.Id == assignment.StudentId)
            .Select(x => new
            {
                StudentUserId = x.UserId,
                ParentUserIds = x.StudentParents.Where(link => link.Parent.Status == ParentStatus.Active)
                    .Select(link => link.Parent.UserId).ToList()
            }).FirstAsync(cancellationToken);
        var recipientIds = recipients.ParentUserIds.Append(recipients.StudentUserId)
            .Append(assignment.Teacher.UserId).Where(x => x != Guid.Empty).Distinct();
        foreach (var recipientId in recipientIds)
        {
            var isTeacher = recipientId == assignment.Teacher.UserId;
            _context.UserNotifications.Add(UserNotification.Create(
                recipientId, "LessonRescheduled", "زمان جلسه آموزشی تغییر کرد",
                $"جلسه {assignment.Instrument.Name} از {oldDateText} ساعت {oldTimeText} به {newDateText} ساعت {newTimeText} منتقل شد.",
                isTeacher ? "/teacher/schedule" : "/profile"));
        }

        await _context.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return Ok(new
        {
            session.Id, session.SessionDate, session.StartTime, session.EndTime,
            session.DurationMinutes, session.ClassroomId, AvailabilitySlotId = newSlot.Id
        });
    }

    private async Task<bool> IsEducationManagerAsync(CancellationToken cancellationToken)
    {
        if (!_currentBranch.HasBranch ||
            !Guid.TryParse(User.FindFirst("user_branch_role_id")?.Value, out var roleId))
            return false;

        return await _context.UserBranchRoles.AnyAsync(x =>
            x.Id == roleId &&
            x.UserBranch.UserId == _currentUser.UserId &&
            x.UserBranch.BranchId == _currentBranch.BranchId &&
            x.UserBranch.IsActive && x.UserBranch.Branch.IsActive &&
            x.IsActive && x.Role.IsActive && x.Role.Name == "EducationManager",
            cancellationToken);
    }

    private static DateTime ToTehranUtc(DateTime local)
    {
        var unspecified = DateTime.SpecifyKind(local, DateTimeKind.Unspecified);
        try { return TimeZoneInfo.ConvertTimeToUtc(unspecified, TimeZoneInfo.FindSystemTimeZoneById("Asia/Tehran")); }
        catch (TimeZoneNotFoundException) { return DateTime.SpecifyKind(unspecified.AddHours(-3.5), DateTimeKind.Utc); }
        catch (InvalidTimeZoneException) { return DateTime.SpecifyKind(unspecified.AddHours(-3.5), DateTimeKind.Utc); }
    }

    private static DateTime ToTehranLocal(DateTime utc)
    {
        var normalized = DateTime.SpecifyKind(utc, DateTimeKind.Utc);
        try { return TimeZoneInfo.ConvertTimeFromUtc(normalized, TimeZoneInfo.FindSystemTimeZoneById("Asia/Tehran")); }
        catch (TimeZoneNotFoundException) { return DateTime.SpecifyKind(normalized.AddHours(3.5), DateTimeKind.Unspecified); }
        catch (InvalidTimeZoneException) { return DateTime.SpecifyKind(normalized.AddHours(3.5), DateTimeKind.Unspecified); }
    }
}

public sealed record ScheduleLessonRequest(Guid AssignmentId, Guid AvailabilitySlotId);
public sealed record CreateCalendarClosureRequest(DateTime Date, string Reason);
public sealed record RescheduleLessonRequest(Guid AvailabilitySlotId, string Reason);
