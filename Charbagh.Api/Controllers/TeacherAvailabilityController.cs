using Charbagh.Domain.Enums;
using Charbagh.Api.Authorization;
using Charbagh.Application.Abstractions.Security;
using Charbagh.Domain.Entities.Education.StudentEducation;
using Charbagh.Infrastructure.Persistence.Context;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using System.Data;

namespace Charbagh.Api.Controllers;

[ApiController]
[Authorize]
[Route("api/[controller]")]
public sealed class TeacherAvailabilityController : ControllerBase
{
    private readonly CharbaghDbContext _context;
    private readonly ICurrentUser _currentUser;
    private readonly ICurrentBranch _currentBranch;
    private readonly TeacherOwnershipGuard _ownershipGuard;

    public TeacherAvailabilityController(CharbaghDbContext context, ICurrentUser currentUser, ICurrentBranch currentBranch, TeacherOwnershipGuard ownershipGuard)
    {
        _context = context;
        _currentUser = currentUser;
        _currentBranch = currentBranch;
        _ownershipGuard = ownershipGuard;
    }

    [HttpGet("classrooms")]
    public async Task<IActionResult> GetClassrooms(CancellationToken cancellationToken)
    {
        if (!_currentBranch.HasBranch) return Forbid();
        var isTeacherContext = await _ownershipGuard.IsActiveTeacherContextAsync(User, cancellationToken);
        var isEducationManager = await IsEducationManagerAsync(cancellationToken);
        var currentTeacherId = isTeacherContext ? await GetCurrentTeacherIdAsync(cancellationToken) : null;
        if ((!currentTeacherId.HasValue || !isTeacherContext) && !isEducationManager) return Forbid();
        var classrooms = await _context.Classrooms.AsNoTracking()
            .Where(x => x.BranchId == _currentBranch.BranchId && x.IsActive && x.Capacity >= 1)
            .OrderBy(x => x.Name)
            .Select(x => new { x.Id, x.Name, x.Code, x.Capacity })
            .ToListAsync(cancellationToken);
        return Ok(classrooms);
    }

    [HttpGet("mine")]
    public async Task<IActionResult> GetMine([FromQuery] DateTime? fromUtc, [FromQuery] DateTime? toUtc, CancellationToken cancellationToken)
    {
        if (!_currentBranch.HasBranch) return Forbid();
        var isTeacherContext = await _ownershipGuard.IsActiveTeacherContextAsync(User, cancellationToken);
        var isEducationManager = await IsEducationManagerAsync(cancellationToken);
        var teacherId = isTeacherContext ? await GetCurrentTeacherIdAsync(cancellationToken) : null;
        if ((!teacherId.HasValue || !isTeacherContext) && !isEducationManager) return Forbid();
        var from = fromUtc ?? DateTime.UtcNow.Date.AddDays(-60);
        var to = toUtc ?? DateTime.UtcNow.Date.AddDays(365);
        var query = _context.TeacherAvailabilitySlots.AsNoTracking()
            .Where(x => x.BranchId == _currentBranch.BranchId && x.StartAtUtc >= from && x.StartAtUtc < to);
        if (isTeacherContext && !isEducationManager && teacherId.HasValue) query = query.Where(x => x.TeacherId == teacherId.Value);
        var slots = await query.OrderBy(x => x.StartAtUtc)
            .Select(x => new { x.Id, x.TeacherId, x.StartAtUtc, x.EndAtUtc,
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
                x.Classroom.Name, x.ClassroomId,
                TeacherName = x.Teacher.User.FirstName + " " + x.Teacher.User.LastName })
            .ToListAsync(cancellationToken);
        return Ok(slots);
    }

    [HttpGet("branch-closures")]
    public async Task<IActionResult> GetBranchClosures(CancellationToken cancellationToken)
    {
        if (!_currentBranch.HasBranch) return Forbid();
        var isTeacher = await _ownershipGuard.IsActiveTeacherContextAsync(User, cancellationToken);
        var isManager = await IsEducationManagerAsync(cancellationToken);
        if (!isTeacher && !isManager) return Forbid();
        var closures = await _context.BranchCalendarClosures.AsNoTracking()
            .Where(x => x.BranchId == _currentBranch.BranchId && x.IsActive)
            .OrderBy(x => x.Date)
            .Select(x => new { x.Id, x.Date, x.Reason })
            .ToListAsync(cancellationToken);
        return Ok(closures);
    }

    [HttpPost]
    public async Task<IActionResult> Create([FromBody] CreateTeacherAvailabilityRequest request, CancellationToken cancellationToken)
    {
        if (!_currentBranch.HasBranch) return Forbid();
        if (request.StartAtUtc.Offset != TimeSpan.Zero || request.EndAtUtc.Offset != TimeSpan.Zero)
            return BadRequest(new { message = "زمان‌ها باید به‌صورت UTC ارسال شوند." });
        var start = request.StartAtUtc.UtcDateTime;
        var end = request.EndAtUtc.UtcDateTime;
        if (start.Date != end.Date || (end - start).TotalMinutes < 30 || (end - start).TotalMinutes > 180)
            return BadRequest(new { message = "هر بازه باید در یک روز و بین ۳۰ تا ۱۸۰ دقیقه باشد." });

        if (!await _ownershipGuard.IsActiveTeacherContextAsync(User, cancellationToken)) return Forbid();
        var teacherId = await GetCurrentTeacherIdAsync(cancellationToken);
        if (!teacherId.HasValue) return Forbid();
        await using var transaction = await _context.Database.BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken);
        var classroom = await _context.Classrooms.FirstOrDefaultAsync(x => x.Id == request.ClassroomId &&
            x.BranchId == _currentBranch.BranchId && x.IsActive && x.Capacity >= 1, cancellationToken);
        if (classroom is null) return BadRequest(new { message = "کلاس انتخاب‌شده فعال یا متعلق به شعبه جاری نیست." });

        var overlaps = await _context.TeacherAvailabilitySlots.AnyAsync(x => x.IsActive &&
            ((x.TeacherId == teacherId.Value) || (x.ClassroomId == classroom.Id)) &&
            x.StartAtUtc < end && x.EndAtUtc > start, cancellationToken);
        var visitOverlap = await _context.EnrollmentRequests.AnyAsync(x =>
            (x.VisitClassroomId == classroom.Id || x.TeacherId == teacherId.Value) &&
            x.Status == EnrollmentRequestStatus.Approved && !x.IntakeCompletedAt.HasValue &&
            x.VisitStartAtUtc < end && x.VisitEndAtUtc > start, cancellationToken);
        var placementOverlap = await _context.PlacementSessions.AnyAsync(x =>
            (x.TeacherId == teacherId.Value || x.ClassroomId == classroom.Id) &&
            x.Status != PlacementSessionStatus.Cancelled && x.Status != PlacementSessionStatus.NoShow &&
            x.StartAtUtc < end && x.EndAtUtc > start, cancellationToken);
        if (overlaps || visitOverlap || placementOverlap) return Conflict(new { message = "این بازه با برنامه مدرس، وقت مراجعه، جلسه تعیین سطح یا ظرفیت اتاق تداخل دارد." });

        var localStart = ToTehranLocal(start);
        var localEnd = ToTehranLocal(end);
        var isClosedDay = await _context.BranchCalendarClosures.AnyAsync(x =>
            x.BranchId == _currentBranch.BranchId && x.IsActive && x.Date == localStart.Date, cancellationToken);
        if (isClosedDay) return Conflict(new { message = "این روز در تقویم شعبه تعطیل یا مسدود شده است." });
        var scheduledSessionOverlap = await _context.LessonSessions.AnyAsync(x =>
            (x.LessonAssignment.TeacherId == teacherId.Value || x.ClassroomId == classroom.Id) &&
            x.Status == LessonSessionStatus.Scheduled &&
            x.SessionDate >= localStart.Date && x.SessionDate < localStart.Date.AddDays(1) &&
            x.StartTime.HasValue && x.EndTime.HasValue &&
            x.StartTime.Value < localEnd.TimeOfDay && x.EndTime.Value > localStart.TimeOfDay, cancellationToken);
        if (scheduledSessionOverlap) return Conflict(new { message = "مدرس در این بازه جلسه برنامه‌ریزی‌شده دیگری دارد." });

        try
        {
            var slot = TeacherAvailabilitySlot.Create(teacherId.Value, _currentBranch.BranchId, classroom.Id, start, end);
            _context.TeacherAvailabilitySlots.Add(slot);
            await _context.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return CreatedAtAction(nameof(GetMine), new { }, new { slot.Id, slot.StartAtUtc, slot.EndAtUtc, slot.ClassroomId });
        }
        catch (ArgumentException exception)
        {
            await transaction.RollbackAsync(cancellationToken);
            return BadRequest(new { message = exception.Message });
        }
    }

    [HttpPost("{id:guid}/deactivate")]
    public async Task<IActionResult> Deactivate(Guid id, CancellationToken cancellationToken)
    {
        if (!await _ownershipGuard.IsActiveTeacherContextAsync(User, cancellationToken)) return Forbid();
        var teacherId = await GetCurrentTeacherIdAsync(cancellationToken);
        if (!teacherId.HasValue) return Forbid();
        var slot = await _context.TeacherAvailabilitySlots.FirstOrDefaultAsync(x =>
            x.Id == id && x.TeacherId == teacherId.Value && x.BranchId == _currentBranch.BranchId, cancellationToken);
        if (slot is null) return NotFound();
        try { slot.Deactivate(); await _context.SaveChangesAsync(cancellationToken); return NoContent(); }
        catch (InvalidOperationException exception) { return Conflict(new { message = exception.Message }); }
    }

    private async Task<bool> IsEducationManagerAsync(CancellationToken cancellationToken)
    {
        if (!_currentBranch.HasBranch || !Guid.TryParse(User.FindFirst("user_branch_role_id")?.Value, out var roleId)) return false;
        return await _context.UserBranchRoles.AnyAsync(x => x.Id == roleId &&
            x.UserBranch.UserId == _currentUser.UserId && x.UserBranch.BranchId == _currentBranch.BranchId &&
            x.UserBranch.IsActive && x.UserBranch.Branch.IsActive && x.IsActive && x.Role.IsActive && x.Role.Name == "EducationManager", cancellationToken);
    }

    private static DateTime ToTehranLocal(DateTime utc)
    {
        var normalized = DateTime.SpecifyKind(utc, DateTimeKind.Utc);
        try { return TimeZoneInfo.ConvertTimeFromUtc(normalized, TimeZoneInfo.FindSystemTimeZoneById("Asia/Tehran")); }
        catch (TimeZoneNotFoundException) { return DateTime.SpecifyKind(normalized.AddHours(3.5), DateTimeKind.Unspecified); }
        catch (InvalidTimeZoneException) { return DateTime.SpecifyKind(normalized.AddHours(3.5), DateTimeKind.Unspecified); }
    }

    private async Task<Guid?> GetCurrentTeacherIdAsync(CancellationToken cancellationToken)
    {
        return await _context.Teachers.Where(x => x.UserId == _currentUser.UserId &&
            x.Status == TeacherStatus.Active && x.User.UserBranches.Any(b => b.BranchId == _currentBranch.BranchId && b.IsActive && b.Branch.IsActive))
            .Select(x => (Guid?)x.Id).FirstOrDefaultAsync(cancellationToken);
    }
}

public sealed record CreateTeacherAvailabilityRequest(DateTimeOffset StartAtUtc, DateTimeOffset EndAtUtc, Guid ClassroomId);
