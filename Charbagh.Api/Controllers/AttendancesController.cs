using MediatR;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Authorization;
using Microsoft.EntityFrameworkCore;
using System.Data;
using Charbagh.Api.Authorization;
using Charbagh.Application.Abstractions.Security;
using Charbagh.Application.Attendances.Create;
using Charbagh.Application.Attendances.GetAll;
using Charbagh.Application.Attendances.GetById;
using Charbagh.Application.Attendances.GetByLessonSession;
using Charbagh.Application.Attendances.SetPresent;
using Charbagh.Application.Attendances.SetAbsent;
using Charbagh.Application.Attendances.SetLate;
using Charbagh.Application.Attendances.SetExcuse;
using Charbagh.Application.Attendances.Update;
using Charbagh.Domain.Entities.Education.StudentEducation;
using Charbagh.Domain.Enums;
using Charbagh.Infrastructure.Persistence.Context;

namespace Charbagh.Api.Controllers;

[ApiController]
[Route("api/[controller]")]
[Authorize]
public sealed class AttendancesController : ControllerBase
{
    private readonly IMediator _mediator;
    private readonly CharbaghDbContext _context;
    private readonly ICurrentUser _currentUser;
    private readonly ICurrentBranch _currentBranch;
    private readonly IPermissionChecker _permissionChecker;
    private readonly TeacherOwnershipGuard _ownershipGuard;

    public AttendancesController(
        IMediator mediator,
        CharbaghDbContext context,
        ICurrentUser currentUser,
        ICurrentBranch currentBranch,
        IPermissionChecker permissionChecker,
        TeacherOwnershipGuard ownershipGuard)
    {
        _mediator = mediator;
        _context = context;
        _currentUser = currentUser;
        _currentBranch = currentBranch;
        _permissionChecker = permissionChecker;
        _ownershipGuard = ownershipGuard;
    }

    [HttpPost]
    [HasPermission("Attendance", PermissionAction.Create)]
    public async Task<IActionResult> Create(CreateAttendanceCommand command, CancellationToken cancellationToken)
    {
        if (!_currentBranch.HasBranch || !_currentUser.IsAuthenticated)
            return BadRequest(new { message = "شعبه یا کاربر فعال مشخص نیست." });
        if (await _ownershipGuard.IsSelfServiceContextAsync(User, cancellationToken)) return Forbid();
        if (!await _ownershipGuard.CanAccessSessionAsync(command.LessonSessionId, User, cancellationToken)) return NotFound();
        if (!await _ownershipGuard.CanEditSessionCardexAsync(command.LessonSessionId, cancellationToken)) return Conflict(new { message = "کارتکس جلسه بسته است؛ برای ویرایش ابتدا آن را بازگشایی کنید." });

        var sessionInBranch = await _context.LessonSessions
            .AnyAsync(x => x.Id == command.LessonSessionId &&
                x.LessonAssignment.Student.User.UserBranches.Any(branch =>
                    branch.BranchId == _currentBranch.BranchId && branch.IsActive),
                cancellationToken);
        if (!sessionInBranch)
            return NotFound(new { message = "جلسه در شعبه فعال پیدا نشد." });

        var result = await _mediator.Send(
            command with { RecordedByUserId = _currentUser.UserId }, cancellationToken);
        return CreatedAtAction(nameof(GetById), new { id = result.Id }, result);
    }

    [HttpGet]
    [HasPermission("Attendance", PermissionAction.View)]
    public async Task<IActionResult> GetAll(CancellationToken cancellationToken)
    {
        if (!_currentBranch.HasBranch)
            return BadRequest(new { message = "ابتدا شعبه فعال را انتخاب کنید." });
        if (await _ownershipGuard.IsTeacherContextAsync(User, cancellationToken) || await _ownershipGuard.IsSelfServiceContextAsync(User, cancellationToken)) return Forbid();

        var result = await _context.Attendances.AsNoTracking()
            .Where(x => x.LessonSession.LessonAssignment.Student.User.UserBranches.Any(branch =>
                branch.BranchId == _currentBranch.BranchId && branch.IsActive))
            .OrderByDescending(x => x.RecordedAt)
            .Select(x => new
            {
                x.Id, x.LessonSessionId, x.Status, x.CheckInAt, x.CheckOutAt,
                x.Reason, x.Note, x.RecordedByUserId, x.RecordedAt
            })
            .ToListAsync(cancellationToken);
        return Ok(result);
    }

    [HttpGet("session/{lessonSessionId:guid}")]
    [HasPermission("Attendance", PermissionAction.View)]
    public async Task<IActionResult> GetByLessonSession(Guid lessonSessionId, CancellationToken cancellationToken)
    {
        if (!await IsAttendanceSessionInActiveBranch(lessonSessionId, cancellationToken) ||
            !await _ownershipGuard.CanAccessSessionAsync(lessonSessionId, User, cancellationToken))
            return NotFound();
        var result = await _mediator.Send(new GetAttendanceByLessonSessionQuery(lessonSessionId), cancellationToken);
        return result is null ? NotFound() : Ok(result);
    }

    [HttpGet("{id:guid}")]
    [HasPermission("Attendance", PermissionAction.View)]
    public async Task<IActionResult> GetById(Guid id, CancellationToken cancellationToken)
    {
        var lessonSessionId = await _context.Attendances.AsNoTracking()
            .Where(x => x.Id == id)
            .Select(x => (Guid?)x.LessonSessionId)
            .FirstOrDefaultAsync(cancellationToken);
        if (lessonSessionId is null || !await IsAttendanceSessionInActiveBranch(lessonSessionId.Value, cancellationToken) ||
            !await _ownershipGuard.CanAccessSessionAsync(lessonSessionId.Value, User, cancellationToken))
            return NotFound();
        var result = await _mediator.Send(new GetAttendanceByIdQuery(id), cancellationToken);
        return result is null ? NotFound() : Ok(result);
    }

    [HttpPut("session/{lessonSessionId:guid}/record")]
    public async Task<IActionResult> RecordForSession(
        Guid lessonSessionId,
        [FromBody] RecordAttendanceRequest request,
        CancellationToken cancellationToken)
    {
        if (!_currentUser.IsAuthenticated || _currentUser.UserId == Guid.Empty)
            return Unauthorized();

        if (!_currentBranch.HasBranch || _currentUser.UserBranchRoleId is null)
            return BadRequest(new { message = "ابتدا شعبه و نقش فعال را انتخاب کنید." });
        if (await _ownershipGuard.IsSelfServiceContextAsync(User, cancellationToken)) return Forbid();
        if (!await _ownershipGuard.CanAccessSessionAsync(lessonSessionId, User, cancellationToken)) return NotFound();
        if (!await _ownershipGuard.CanEditSessionCardexAsync(lessonSessionId, cancellationToken)) return Conflict(new { message = "کارتکس جلسه بسته است؛ برای ویرایش ابتدا آن را بازگشایی کنید." });

        var canCreate = await _permissionChecker.HasPermissionAsync(
            _currentUser.UserId, _currentBranch.BranchId, "Attendance",
            PermissionAction.Create, cancellationToken, _currentUser.UserBranchRoleId);
        var canUpdate = await _permissionChecker.HasPermissionAsync(
            _currentUser.UserId, _currentBranch.BranchId, "Attendance",
            PermissionAction.Update, cancellationToken, _currentUser.UserBranchRoleId);

        await using var transaction = await _context.Database.BeginTransactionAsync(
            IsolationLevel.Serializable, cancellationToken);

        var session = await _context.LessonSessions
            .Include(x => x.LessonAssignment)
                .ThenInclude(x => x.Student)
                    .ThenInclude(x => x.User)
                        .ThenInclude(x => x.UserBranches)
            .FirstOrDefaultAsync(x => x.Id == lessonSessionId, cancellationToken);

        if (session is null)
            return NotFound(new { message = "جلسه آموزشی پیدا نشد." });

        var belongsToBranch = session.LessonAssignment.Student.User.UserBranches.Any(
            x => x.BranchId == _currentBranch.BranchId && x.IsActive);
        if (!belongsToBranch)
            return Forbid();

        var existing = await _context.Attendances
            .FirstOrDefaultAsync(x => x.LessonSessionId == lessonSessionId, cancellationToken);

        if (existing is null && !canCreate)
            return Forbid();
        if (existing is not null && !canUpdate)
            return Forbid();

        if (session.Status == LessonSessionStatus.Cancelled ||
            session.Status == LessonSessionStatus.TeacherAbsent ||
            session.Status == LessonSessionStatus.StudentAbsent)
            return Conflict(new { message = "برای جلسه لغوشده یا جلسه‌ای که غیبت آن ثبت شده، امکان ثبت حضور و غیاب وجود ندارد." });

        if (!Enum.IsDefined(typeof(AttendanceStatus), request.Status))
            return BadRequest(new { message = "وضعیت حضور و غیاب معتبر نیست." });

        try
        {
            if (existing is null)
            {
                existing = Attendance.Create(
                    lessonSessionId,
                    request.Status,
                    request.CheckInAt,
                    request.CheckOutAt,
                    request.Reason,
                    request.Note,
                    _currentUser.UserId);
                await _context.Attendances.AddAsync(existing, cancellationToken);
            }
            else
            {
                existing.Record(
                    request.Status,
                    request.CheckInAt,
                    request.CheckOutAt,
                    request.Reason,
                    request.Note,
                    _currentUser.UserId);
            }

            await _context.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);

            return Ok(new
            {
                existing.Id,
                existing.LessonSessionId,
                existing.Status,
                existing.CheckInAt,
                existing.CheckOutAt,
                existing.Reason,
                existing.Note,
                existing.RecordedByUserId,
                existing.RecordedAt
            });
        }
        catch (ArgumentException exception)
        {
            return BadRequest(new { message = exception.Message });
        }
    }

    [HttpPatch("{id:guid}/set-present")]
    [HasPermission("Attendance", PermissionAction.Update)]
    public async Task<IActionResult> SetPresent(Guid id, CancellationToken cancellationToken)
    {
        if (await _ownershipGuard.IsSelfServiceContextAsync(User, cancellationToken)) return Forbid();
        if (!await IsAttendanceInActiveBranch(id, cancellationToken) ||
            !await _ownershipGuard.CanAccessAttendanceAsync(id, User, cancellationToken))
            return NotFound();
        if (!await _ownershipGuard.CanEditAttendanceCardexAsync(id, cancellationToken)) return Conflict(new { message = "کارتکس جلسه بسته است؛ برای ویرایش ابتدا آن را بازگشایی کنید." });
        var result = await _mediator.Send(new SetPresentAttendanceCommand(id), cancellationToken);
        return Ok(result);
    }

    [HttpPatch("{id:guid}/set-absent")]
    [HasPermission("Attendance", PermissionAction.Update)]
    public async Task<IActionResult> SetAbsent(Guid id, CancellationToken cancellationToken)
    {
        if (!await IsAttendanceInActiveBranch(id, cancellationToken) ||
            !await _ownershipGuard.CanAccessAttendanceAsync(id, User, cancellationToken))
            return NotFound();
        if (await _ownershipGuard.IsSelfServiceContextAsync(User, cancellationToken)) return Forbid();
        if (!await _ownershipGuard.CanEditAttendanceCardexAsync(id, cancellationToken)) return Conflict(new { message = "کارتکس جلسه بسته است؛ برای ویرایش ابتدا آن را بازگشایی کنید." });
        var result = await _mediator.Send(new SetAbsentAttendanceCommand(id), cancellationToken);
        return Ok(result);
    }

    [HttpPatch("{id:guid}/set-late")]
    [HasPermission("Attendance", PermissionAction.Update)]
    public async Task<IActionResult> SetLate(Guid id, CancellationToken cancellationToken)
    {
        if (!await IsAttendanceInActiveBranch(id, cancellationToken) ||
            !await _ownershipGuard.CanAccessAttendanceAsync(id, User, cancellationToken))
            return NotFound();
        if (await _ownershipGuard.IsSelfServiceContextAsync(User, cancellationToken)) return Forbid();
        if (!await _ownershipGuard.CanEditAttendanceCardexAsync(id, cancellationToken)) return Conflict(new { message = "کارتکس جلسه بسته است؛ برای ویرایش ابتدا آن را بازگشایی کنید." });
        var result = await _mediator.Send(new SetLateAttendanceCommand(id), cancellationToken);
        return Ok(result);
    }

    [HttpPatch("{id:guid}/set-excuse")]
    [HasPermission("Attendance", PermissionAction.Update)]
    public async Task<IActionResult> SetExcuse(Guid id, CancellationToken cancellationToken)
    {
        if (!await IsAttendanceInActiveBranch(id, cancellationToken) ||
            !await _ownershipGuard.CanAccessAttendanceAsync(id, User, cancellationToken))
            return NotFound();
        if (await _ownershipGuard.IsSelfServiceContextAsync(User, cancellationToken)) return Forbid();
        if (!await _ownershipGuard.CanEditAttendanceCardexAsync(id, cancellationToken)) return Conflict(new { message = "کارتکس جلسه بسته است؛ برای ویرایش ابتدا آن را بازگشایی کنید." });
        var result = await _mediator.Send(new SetExcuseAttendanceCommand(id), cancellationToken);
        return Ok(result);
    }

    [HttpPut("{id:guid}")]
    [HasPermission("Attendance", PermissionAction.Update)]
    public async Task<IActionResult> Update(Guid id, UpdateAttendanceCommand command, CancellationToken cancellationToken)
    {
        if (id != command.Id)
            return BadRequest();

        if (await _ownershipGuard.IsSelfServiceContextAsync(User, cancellationToken)) return Forbid();
        if (!await IsAttendanceInActiveBranch(id, cancellationToken) ||
            !await _ownershipGuard.CanAccessAttendanceAsync(id, User, cancellationToken))
            return NotFound();
        if (!await _ownershipGuard.CanEditAttendanceCardexAsync(id, cancellationToken)) return Conflict(new { message = "کارتکس جلسه بسته است؛ برای ویرایش ابتدا آن را بازگشایی کنید." });
        var result = await _mediator.Send(command, cancellationToken);
        return Ok(result);
    }

    private async Task<bool> IsAttendanceSessionInActiveBranch(Guid lessonSessionId, CancellationToken cancellationToken)
    {
        if (!_currentBranch.HasBranch)
            return false;

        return await _context.LessonSessions.AsNoTracking()
            .AnyAsync(x => x.Id == lessonSessionId &&
                x.LessonAssignment.Student.User.UserBranches.Any(branch =>
                    branch.BranchId == _currentBranch.BranchId && branch.IsActive),
                cancellationToken);
    }

    private async Task<bool> IsAttendanceInActiveBranch(Guid attendanceId, CancellationToken cancellationToken)
    {
        var lessonSessionId = await _context.Attendances.AsNoTracking()
            .Where(x => x.Id == attendanceId)
            .Select(x => (Guid?)x.LessonSessionId)
            .FirstOrDefaultAsync(cancellationToken);

        return lessonSessionId.HasValue &&
            await IsAttendanceSessionInActiveBranch(lessonSessionId.Value, cancellationToken);
    }
}

public sealed record RecordAttendanceRequest(
    AttendanceStatus Status,
    DateTime? CheckInAt,
    DateTime? CheckOutAt,
    string? Reason,
    string? Note);
