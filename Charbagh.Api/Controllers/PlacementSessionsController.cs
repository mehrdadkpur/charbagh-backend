using Charbagh.Api.Authorization;
using Charbagh.Application.Abstractions.Security;
using Charbagh.Domain.Entities.Education.StudentEducation;
using Charbagh.Domain.Entities.Identity;
using Charbagh.Domain.Enums;
using Charbagh.Infrastructure.Persistence.Context;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Charbagh.Api.Controllers;

[ApiController]
[Route("api/[controller]")]
[Authorize]
public sealed class PlacementSessionsController : ControllerBase
{
    private readonly CharbaghDbContext _context;
    private readonly ICurrentUser _currentUser;
    private readonly ICurrentBranch _currentBranch;

    public PlacementSessionsController(CharbaghDbContext context, ICurrentUser currentUser, ICurrentBranch currentBranch)
    {
        _context = context;
        _currentUser = currentUser;
        _currentBranch = currentBranch;
    }

    [HttpPost]
    [HasPermission("EnrollmentRequests", PermissionAction.Approve)]
    public async Task<IActionResult> Schedule([FromBody] SchedulePlacementSessionRequest body, CancellationToken cancellationToken)
    {
        if (!await IsEducationManagerAsync(cancellationToken)) return Forbid();
        if (!_currentBranch.HasBranch || body.EnrollmentRequestId == Guid.Empty || body.ClassroomId == Guid.Empty ||
            body.StartAtUtc.Offset != TimeSpan.Zero || body.DurationMinutes is < 15 or > 90)
            return BadRequest(new { message = "درخواست، شعبه، اتاق و زمان جلسه تعیین سطح معتبر نیست." });

        var start = body.StartAtUtc.UtcDateTime;
        var end = start.AddMinutes(body.DurationMinutes);
        if (start <= DateTime.UtcNow) return BadRequest(new { message = "زمان جلسه تعیین سطح باید در آینده باشد." });

        await using var transaction = await _context.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable, cancellationToken);
        var request = await _context.EnrollmentRequests.Include(x => x.Student).ThenInclude(x => x.User).Include(x => x.Instrument)
            .FirstOrDefaultAsync(x => x.Id == body.EnrollmentRequestId, cancellationToken);
        if (request is null) return NotFound(new { message = "درخواست ثبت‌نام پیدا نشد." });
        if (request.Status is EnrollmentRequestStatus.Rejected or EnrollmentRequestStatus.Approved or EnrollmentRequestStatus.ConvertedToAssignment)
            return Conflict(new { message = "این درخواست در وضعیت فعلی قابل زمان‌بندی تعیین سطح نیست." });
        if (!await _context.UserBranches.AnyAsync(x => x.UserId == request.Student.UserId &&
            x.BranchId == _currentBranch.BranchId && x.IsActive && x.Branch.IsActive, cancellationToken))
            return Forbid();

        var teacherId = body.TeacherId ?? request.TeacherId;
        if (!teacherId.HasValue)
            return BadRequest(new { message = "برای جلسه تعیین سطح باید مدرس انتخاب شود." });

        var teacher = await _context.Teachers.Include(x => x.TeacherInstruments)
            .FirstOrDefaultAsync(x => x.Id == teacherId.Value && x.Status == TeacherStatus.Active, cancellationToken);
        if (teacher is null || !teacher.TeacherInstruments.Any(x => x.InstrumentId == request.InstrumentId && x.IsActive))
            return BadRequest(new { message = "مدرس انتخاب‌شده فعال نیست یا ساز این درخواست را تدریس نمی‌کند." });

        var classroom = await _context.Classrooms.FirstOrDefaultAsync(x => x.Id == body.ClassroomId &&
            x.BranchId == _currentBranch.BranchId && x.IsActive && x.Capacity >= 1, cancellationToken);
        if (classroom is null) return BadRequest(new { message = "اتاق انتخاب‌شده فعال یا متعلق به شعبه جاری نیست." });

        var hasActivePlacementForRequest = await _context.PlacementSessions.AnyAsync(x =>
            x.EnrollmentRequestId == request.Id &&
            x.Status != PlacementSessionStatus.Cancelled && x.Status != PlacementSessionStatus.NoShow,
            cancellationToken);
        if (hasActivePlacementForRequest)
            return Conflict(new { message = "برای این درخواست جلسه تعیین سطح فعالی از قبل ثبت شده است." });

        var hasAvailability = await _context.TeacherAvailabilitySlots.AnyAsync(x =>
            x.TeacherId == teacher.Id && x.BranchId == _currentBranch.BranchId && x.ClassroomId == classroom.Id &&
            x.IsActive && !x.IsBooked && x.StartAtUtc <= start && x.EndAtUtc >= end, cancellationToken);
        if (!hasAvailability)
            return Conflict(new { message = "مدرس برای این بازه زمانی و اتاق، زمان آزاد ثبت نکرده است." });

        var placementConflict = await _context.PlacementSessions.AnyAsync(x =>
            (x.TeacherId == teacher.Id || x.ClassroomId == classroom.Id || x.EnrollmentRequest.StudentId == request.StudentId) &&
            x.Status != PlacementSessionStatus.Cancelled && x.Status != PlacementSessionStatus.NoShow &&
            x.StartAtUtc < end && x.EndAtUtc > start, cancellationToken);
        var localStart = ToTehranLocal(start);
        var localEnd = ToTehranLocal(end);
        var lessonConflict = await _context.LessonSessions.AnyAsync(x =>
            (x.ClassroomId == classroom.Id || x.LessonAssignment.TeacherId == teacher.Id || x.LessonAssignment.StudentId == request.StudentId) &&
            x.Status == LessonSessionStatus.Scheduled &&
            x.SessionDate.Date == localStart.Date &&
            x.StartTime.HasValue && x.EndTime.HasValue &&
            x.StartTime.Value < localEnd.TimeOfDay && x.EndTime.Value > localStart.TimeOfDay,
            cancellationToken);
        if (placementConflict || lessonConflict)
            return Conflict(new { message = "مدرس یا اتاق در این بازه زمانی قبلاً برنامه‌ریزی شده است." });

        try
        {
            if (request.Status == EnrollmentRequestStatus.Pending)
                request.Review(EnrollmentRequestStatus.Reviewing, "جلسه تعیین سطح در حال برنامه‌ریزی است.", _currentUser.UserId);
            var session = PlacementSession.Schedule(request.Id, teacher.Id, classroom.Id, start, end, _currentUser.UserId);
            await _context.PlacementSessions.AddAsync(session, cancellationToken);
            QueueNotification(request.Student.UserId, "PlacementScheduled", "جلسه تعیین سطح شما برنامه‌ریزی شد",
                $"جلسه تعیین سطح ساز {request.Instrument.Name} در زمان اعلام‌شده برنامه‌ریزی شد.", "/profile/requests");
            QueueNotification(teacher.UserId, "PlacementScheduled", "جلسه تعیین سطح جدید",
                $"جلسه تعیین سطح برای {request.Student.User.FullName} برنامه‌ریزی شد.", "/teacher/placement-sessions");
            await _context.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return CreatedAtAction(nameof(GetTeacherMine), new { }, new
            {
                session.Id, session.EnrollmentRequestId, session.TeacherId, session.ClassroomId,
                session.StartAtUtc, session.EndAtUtc, session.Status
            });
        }
        catch (InvalidOperationException exception)
        {
            await transaction.RollbackAsync(cancellationToken);
            return Conflict(new { message = exception.Message });
        }
        catch (ArgumentException exception)
        {
            await transaction.RollbackAsync(cancellationToken);
            return BadRequest(new { message = exception.Message });
        }
    }

    [HttpPost("{id:guid}/cancel")]
    [HasPermission("EnrollmentRequests", PermissionAction.Approve)]
    public async Task<IActionResult> Cancel(Guid id, CancellationToken cancellationToken)
    {
        if (!await IsEducationManagerAsync(cancellationToken)) return Forbid();
        var session = await _context.PlacementSessions.Include(x => x.EnrollmentRequest).ThenInclude(x => x.Student).ThenInclude(x => x.User)
            .FirstOrDefaultAsync(x => x.Id == id, cancellationToken);
        if (session is null) return NotFound();
        if (!_currentBranch.HasBranch || !await _context.UserBranches.AnyAsync(x =>
            x.UserId == session.EnrollmentRequest.Student.UserId && x.BranchId == _currentBranch.BranchId &&
            x.IsActive && x.Branch.IsActive, cancellationToken)) return Forbid();
        try
        {
            session.Cancel();
            var teacherUserId = await _context.Teachers.Where(x => x.Id == session.TeacherId)
                .Select(x => x.UserId).FirstAsync(cancellationToken);
            QueueNotification(session.EnrollmentRequest.Student.UserId, "PlacementCancelled", "جلسه تعیین سطح لغو شد",
                "جلسه تعیین سطح شما لغو شده است. آموزشگاه زمان جدید را اطلاع‌رسانی خواهد کرد.", "/profile/requests");
            QueueNotification(teacherUserId, "PlacementCancelled", "جلسه تعیین سطح لغو شد",
                $"جلسه تعیین سطح هنرجو {session.EnrollmentRequest.Student.User.FullName} لغو شد.", "/teacher/placement-sessions");
            await _context.SaveChangesAsync(cancellationToken);
            return Ok(new { session.Id, session.Status });
        }
        catch (InvalidOperationException exception) { return Conflict(new { message = exception.Message }); }
    }

    [HttpGet("teacher-mine")]
    public async Task<IActionResult> GetTeacherMine(CancellationToken cancellationToken)
    {
        if (!await IsCurrentTeacherAsync(cancellationToken)) return Forbid();
        var sessions = await _context.PlacementSessions.AsNoTracking()
            .Where(x => x.Teacher.UserId == _currentUser.UserId && x.Teacher.Status == TeacherStatus.Active &&
                x.Teacher.User.UserBranches.Any(b => b.BranchId == _currentBranch.BranchId && b.IsActive && b.Branch.IsActive) &&
                x.EnrollmentRequest.Student.User.UserBranches.Any(b => b.BranchId == _currentBranch.BranchId && b.IsActive && b.Branch.IsActive))
            .OrderBy(x => x.StartAtUtc)
            .Select(x => new
            {
                x.Id, x.EnrollmentRequestId, x.StartAtUtc, x.EndAtUtc, x.Status,
                StudentId = x.EnrollmentRequest.StudentId,
                x.AssessedLevel, x.AssessmentNotes, x.ReviewNotes, x.AssessedAtUtc,
                StudentName = x.EnrollmentRequest.Student.User.FirstName + " " + x.EnrollmentRequest.Student.User.LastName,
                StudentCode = x.EnrollmentRequest.Student.StudentCode,
                InstrumentName = x.EnrollmentRequest.Instrument.Name,
                x.ClassroomId,
                ClassroomName = x.Classroom.Name
            })
            .ToListAsync(cancellationToken);
        return Ok(sessions);
    }

    [HttpPost("{id:guid}/assessment")]
    public async Task<IActionResult> SubmitAssessment(Guid id, [FromBody] SubmitPlacementAssessmentRequest body, CancellationToken cancellationToken)
    {
        if (!await IsCurrentTeacherAsync(cancellationToken)) return Forbid();
        var teacherId = await _context.Teachers.Where(x => x.UserId == _currentUser.UserId && x.Status == TeacherStatus.Active)
            .Select(x => (Guid?)x.Id).FirstOrDefaultAsync(cancellationToken);
        if (!teacherId.HasValue) return Forbid();

        var session = await _context.PlacementSessions.FirstOrDefaultAsync(x => x.Id == id, cancellationToken);
        if (session is null) return NotFound();
        if (session.TeacherId != teacherId.Value) return Forbid();
        try
        {
            session.SubmitAssessment(body.AssessedLevel, body.Notes);
            var managerIds = await _context.UserBranchRoles
                .Where(x => x.UserBranch.BranchId == _currentBranch.BranchId && x.UserBranch.IsActive &&
                    x.IsActive && x.Role.IsActive && x.Role.Name == "EducationManager")
                .Select(x => x.UserBranch.UserId).Distinct().ToListAsync(cancellationToken);
            foreach (var managerId in managerIds)
                QueueNotification(managerId, "PlacementAssessmentSubmitted", "ارزیابی تعیین سطح آماده بررسی است",
                    $"مدرس نتیجه تعیین سطح {session.Id} را ثبت کرده است.", "/dashboard/enrollment-requests");
            await _context.SaveChangesAsync(cancellationToken);
            return Ok(new { session.Id, session.Status, session.AssessedLevel, session.AssessedAtUtc });
        }
        catch (InvalidOperationException exception) { return Conflict(new { message = exception.Message }); }
        catch (ArgumentException exception) { return BadRequest(new { message = exception.Message }); }
    }

    [HttpPost("{id:guid}/review")]
    [HasPermission("EnrollmentRequests", PermissionAction.Approve)]
    public async Task<IActionResult> ReviewAssessment(Guid id, [FromBody] ReviewPlacementAssessmentRequest body, CancellationToken cancellationToken)
    {
        if (!await IsEducationManagerAsync(cancellationToken)) return Forbid();
        await using var transaction = await _context.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable, cancellationToken);
        var session = await _context.PlacementSessions.Include(x => x.EnrollmentRequest).ThenInclude(x => x.Student)
            .FirstOrDefaultAsync(x => x.Id == id, cancellationToken);
        if (session is null) return NotFound();
        if (!_currentBranch.HasBranch || !await _context.UserBranches.AnyAsync(x =>
            x.UserId == session.EnrollmentRequest.Student.UserId && x.BranchId == _currentBranch.BranchId &&
            x.IsActive && x.Branch.IsActive, cancellationToken)) return Forbid();

        try
        {
            session.ReviewAssessment(body.Approved, body.ReviewNotes, _currentUser.UserId);
            if (body.Approved)
                session.EnrollmentRequest.Review(EnrollmentRequestStatus.Approved,
                    body.ReviewNotes ?? "نتیجه جلسه تعیین سطح تأیید شد. پرونده هنرجو را تکمیل کنید.", _currentUser.UserId);
            var teacherUserId = await _context.Teachers.Where(x => x.Id == session.TeacherId)
                .Select(x => x.UserId).FirstAsync(cancellationToken);
            QueueNotification(session.EnrollmentRequest.Student.UserId, "PlacementReviewed",
                body.Approved ? "نتیجه تعیین سطح تأیید شد" : "نتیجه تعیین سطح نیازمند اصلاح است",
                body.Approved ? "نتیجه تعیین سطح شما تأیید شد. برای تکمیل پرونده با آموزشگاه در ارتباط باشید."
                    : (body.ReviewNotes ?? "نتیجه تعیین سطح برای اصلاح به مدرس بازگردانده شد."), "/profile/requests");
            QueueNotification(teacherUserId, "PlacementReviewed",
                body.Approved ? "ارزیابی تعیین سطح تأیید شد" : "ارزیابی نیازمند اصلاح است",
                body.Approved ? "مسئول آموزش نتیجه تعیین سطح را تأیید کرد."
                    : (body.ReviewNotes ?? "مسئول آموزش درخواست اصلاح ارزیابی را ثبت کرد."), "/teacher/placement-sessions");
            await _context.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return Ok(new { session.Id, session.Status, session.ReviewNotes, session.ReviewedAtUtc });
        }
        catch (InvalidOperationException exception)
        {
            await transaction.RollbackAsync(cancellationToken);
            return Conflict(new { message = exception.Message });
        }
        catch (ArgumentException exception)
        {
            await transaction.RollbackAsync(cancellationToken);
            return BadRequest(new { message = exception.Message });
        }
    }

    private void QueueNotification(Guid userId, string type, string title, string message, string? targetUrl)
    {
        _context.UserNotifications.Add(UserNotification.Create(userId, type, title, message, targetUrl));
    }

    private async Task<bool> IsCurrentTeacherAsync(CancellationToken cancellationToken)
    {
        if (!_currentBranch.HasBranch || !Guid.TryParse(User.FindFirst("user_branch_role_id")?.Value, out var roleId)) return false;
        return await _context.UserBranchRoles.AnyAsync(x => x.Id == roleId &&
            x.UserBranch.UserId == _currentUser.UserId && x.UserBranch.BranchId == _currentBranch.BranchId &&
            x.UserBranch.IsActive && x.UserBranch.Branch.IsActive && x.IsActive && x.Role.IsActive &&
            x.Role.Name == "Teacher", cancellationToken);
    }

    private async Task<bool> IsEducationManagerAsync(CancellationToken cancellationToken)
    {
        if (!_currentBranch.HasBranch || !Guid.TryParse(User.FindFirst("user_branch_role_id")?.Value, out var roleId)) return false;
        return await _context.UserBranchRoles.AnyAsync(x => x.Id == roleId &&
            x.UserBranch.UserId == _currentUser.UserId && x.UserBranch.BranchId == _currentBranch.BranchId &&
            x.UserBranch.IsActive && x.UserBranch.Branch.IsActive && x.IsActive && x.Role.IsActive &&
            x.Role.Name == "EducationManager", cancellationToken);
    }

    private static DateTime ToTehranLocal(DateTime utc)
    {
        var zone = TimeZoneInfo.FindSystemTimeZoneById("Asia/Tehran");
        return TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(utc, DateTimeKind.Utc), zone);
    }
}

public sealed record SchedulePlacementSessionRequest(Guid EnrollmentRequestId, Guid? TeacherId, Guid ClassroomId, DateTimeOffset StartAtUtc, int DurationMinutes);
public sealed record SubmitPlacementAssessmentRequest(TeachingLevel AssessedLevel, string? Notes);
public sealed record ReviewPlacementAssessmentRequest(bool Approved, string? ReviewNotes);
