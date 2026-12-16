using Charbagh.Api.Authorization;
using Charbagh.Application.Abstractions.Security;
using Charbagh.Domain.Enums;
using Charbagh.Infrastructure.Persistence.Context;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Charbagh.Api.Controllers;

[ApiController]
[Route("api/[controller]")]
[Authorize]
public sealed class DashboardController : ControllerBase
{
    private readonly CharbaghDbContext _context;
    private readonly ICurrentUser _currentUser;
    private readonly ICurrentBranch _currentBranch;
    private readonly IPermissionChecker _permissionChecker;

    public DashboardController(
        CharbaghDbContext context,
        ICurrentUser currentUser,
        ICurrentBranch currentBranch,
        IPermissionChecker permissionChecker)
    {
        _context = context;
        _currentUser = currentUser;
        _currentBranch = currentBranch;
        _permissionChecker = permissionChecker;
    }

    [HttpGet("stats")]
    public async Task<IActionResult> GetStats(
        [FromServices] MediatR.ISender sender,
        CancellationToken cancellationToken)
    {
        var result = await sender.Send(
            new Charbagh.Application.Dashboard.GetStats.GetDashboardStatsQuery(),
            cancellationToken);
        return Ok(result);
    }

    [HttpGet("education-overview")]
    public async Task<IActionResult> GetEducationOverview(
        [FromQuery] DateOnly? date,
        CancellationToken cancellationToken)
    {
        if (!_currentUser.IsAuthenticated || _currentUser.UserId == Guid.Empty)
            return Unauthorized();

        if (!_currentBranch.HasBranch)
            return BadRequest(new { message = "ابتدا شعبه فعال را انتخاب کنید." });

        var branchId = _currentBranch.BranchId;
        var roleId = _currentUser.UserBranchRoleId;

        var roleName = await _context.UserBranchRoles
            .AsNoTracking()
            .Where(x => x.Id == roleId && x.UserBranch.UserId == _currentUser.UserId &&
                        x.UserBranch.BranchId == branchId && x.IsActive &&
                        x.UserBranch.IsActive && x.Role.IsActive)
            .Select(x => x.Role.Name)
            .FirstOrDefaultAsync(cancellationToken);

        if (roleName is null)
            return Forbid();

        var canViewRequests = await _permissionChecker.HasPermissionAsync(
            _currentUser.UserId, branchId, "EnrollmentRequests",
            PermissionAction.View, cancellationToken, roleId);
        var canViewAssignments = await _permissionChecker.HasPermissionAsync(
            _currentUser.UserId, branchId, "LessonAssignments",
            PermissionAction.View, cancellationToken, roleId);
        var canViewSessions = await _permissionChecker.HasPermissionAsync(
            _currentUser.UserId, branchId, "LessonSessions",
            PermissionAction.View, cancellationToken, roleId);
        var canViewAttendance = await _permissionChecker.HasPermissionAsync(
            _currentUser.UserId, branchId, "Attendance",
            PermissionAction.View, cancellationToken, roleId);

        var isTeacher = string.Equals(roleName, "Teacher", StringComparison.OrdinalIgnoreCase);
        var isStudent = string.Equals(roleName, "Student", StringComparison.OrdinalIgnoreCase);

        var branchStudentFilter = _context.Students.Where(student =>
            student.User.UserBranches.Any(userBranch =>
                userBranch.BranchId == branchId && userBranch.IsActive));

        var assignments = _context.LessonAssignments.AsNoTracking().AsQueryable();
        if (isTeacher)
            assignments = assignments.Where(x => x.Teacher.UserId == _currentUser.UserId &&\n                branchStudentFilter.Any(s => s.Id == x.StudentId));
        else if (isStudent)
            assignments = assignments.Where(x => x.Student.UserId == _currentUser.UserId &&\n                branchStudentFilter.Any(s => s.Id == x.StudentId));
        else
            assignments = assignments.Where(x => branchStudentFilter.Any(s => s.Id == x.StudentId));

        var activeAssignments = canViewAssignments
            ? await assignments.CountAsync(x => x.Status == LessonAssignmentStatus.Active, cancellationToken)
            : 0;

        var requests = _context.EnrollmentRequests.AsNoTracking().AsQueryable();
        if (isStudent)
            requests = requests.Where(x => x.Student.UserId == _currentUser.UserId &&\n                branchStudentFilter.Any(s => s.Id == x.StudentId));
        else if (isTeacher)
            requests = requests.Where(x => x.Teacher != null && x.Teacher.UserId == _currentUser.UserId &&\n                branchStudentFilter.Any(s => s.Id == x.StudentId));
        else
            requests = requests.Where(x => branchStudentFilter.Any(s => s.Id == x.StudentId));

        var pendingRequests = canViewRequests
            ? await requests.CountAsync(
                x => x.Status == EnrollmentRequestStatus.Pending ||
                     x.Status == EnrollmentRequestStatus.Reviewing ||
                     x.Status == EnrollmentRequestStatus.NeedsRevision,
                cancellationToken)
            : 0;

        var sessions = _context.LessonSessions
            .AsNoTracking()
            .Where(x => assignments.Any(a => a.Id == x.LessonAssignmentId));

        var today = (date ?? DateOnly.FromDateTime(DateTime.UtcNow)).ToDateTime(TimeOnly.MinValue);
        var tomorrow = today.AddDays(1);
        var todaySessions = canViewSessions
            ? await sessions.CountAsync(x => x.SessionDate >= today && x.SessionDate < tomorrow &&
                x.Status == LessonSessionStatus.Scheduled, cancellationToken)
            : 0;

        var attendanceToRecord = canViewAttendance
            ? await sessions.CountAsync(x => x.SessionDate.Date == today &&
                x.Status == LessonSessionStatus.Scheduled && x.Attendance == null,
                cancellationToken)
            : 0;

        var upcomingSessions = canViewSessions
            ? await sessions
                .Where(x => x.SessionDate >= today &&
                    x.Status == LessonSessionStatus.Scheduled)
                .OrderBy(x => x.SessionDate)
                .ThenBy(x => x.StartTime)
                .Take(6)
                .Select(x => new
                {
                    x.Id,
                    x.SessionDate,
                    x.StartTime,
                    x.EndTime,
                    StudentName = x.LessonAssignment.Student.User.FirstName + " " +
                                  x.LessonAssignment.Student.User.LastName,
                    TeacherName = x.LessonAssignment.Teacher.User.FirstName + " " +
                                  x.LessonAssignment.Teacher.User.LastName,
                    InstrumentName = x.LessonAssignment.Instrument.Name
                })
                .ToListAsync(cancellationToken)
            : [];

        return Ok(new
        {
            PendingEnrollmentRequests = pendingRequests,
            ActiveLessonAssignments = activeAssignments,
            TodayScheduledSessions = todaySessions,
            AttendanceToRecord = attendanceToRecord,
            CanViewEnrollmentRequests = canViewRequests,
            CanViewLessonAssignments = canViewAssignments,
            CanViewLessonSessions = canViewSessions,
            CanViewAttendance = canViewAttendance,
            UpcomingSessions = upcomingSessions
        });
    }
}
