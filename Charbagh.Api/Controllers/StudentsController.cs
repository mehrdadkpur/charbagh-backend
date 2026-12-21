using MediatR;
using Microsoft.AspNetCore.Mvc;
using Charbagh.Application.Students.Activate;
using Charbagh.Application.Students.Create;
using Charbagh.Application.Students.GetById;
using Charbagh.Application.Students.GetAll;
using Charbagh.Application.Students.Update;
using Charbagh.Application.Students.Block;
using Charbagh.Application.Students.Suspend;
using Charbagh.Application.Students.Unblock;
using Charbagh.Api.Authorization;
using Charbagh.Domain.Enums;
using Microsoft.AspNetCore.Authorization;
using Microsoft.EntityFrameworkCore;
using Charbagh.Application.Abstractions.Security;
using Charbagh.Infrastructure.Persistence.Context;

namespace Charbagh.Api.Controllers;

[ApiController]
[Route("api/[controller]")]
[Authorize]
public sealed class StudentsController : ControllerBase
{
    private readonly IMediator _mediator;
    private readonly CharbaghDbContext _context;
    private readonly ICurrentUser _currentUser;
    private readonly ICurrentBranch _currentBranch;
    private readonly IPermissionChecker _permissionChecker;
    private readonly TeacherOwnershipGuard _ownershipGuard;

    public StudentsController(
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
    [HasPermission("Students", PermissionAction.Create)]
    public async Task<IActionResult> Create([FromBody] CreateStudentCommand command, CancellationToken cancellationToken)
    {
        var result = await _mediator.Send(command, cancellationToken);

        return CreatedAtAction( nameof(Application.Students.GetById), new { id = result.Id }, result);
    }

    [HttpGet]
    [HasPermission("Students", PermissionAction.View)]
    public async Task<IActionResult> GetAll ( CancellationToken cancellationToken)
    {
        if (await _ownershipGuard.IsTeacherContextAsync(User, cancellationToken) ||
            await _ownershipGuard.IsStudentContextAsync(User, cancellationToken) ||
            await _ownershipGuard.IsParentContextAsync(User, cancellationToken)) return Forbid();
        var result = await _mediator.Send(new GetAllStudentsQuery(), cancellationToken);
        var branchStudentIds = await _ownershipGuard.GetBranchStudentIdsAsync(cancellationToken);
        return Ok(result.Where(x => branchStudentIds.Contains(x.Id)).ToList());
    }

    [HttpGet("{id:guid}")]
    [HasPermission("Students", PermissionAction.View)]
    public async Task<IActionResult> GetById(Guid id , CancellationToken cancellationToken)
        {
            if (!await _ownershipGuard.CanAccessStudentAsync(id, User, cancellationToken)) return NotFound();
            if (await _ownershipGuard.IsTeacherContextAsync(User, cancellationToken))
            {
                var teacherView = await _context.Students.AsNoTracking()
                    .Where(x => x.Id == id && x.User.UserBranches.Any(b =>
                        b.BranchId == _currentBranch.BranchId && b.IsActive && b.Branch.IsActive))
                    .Select(x => new
                    {
                        x.Id,
                        x.StudentCode,
                        x.User.FirstName,
                        x.User.LastName,
                        x.User.ProfileImageUrl
                    })
                    .FirstOrDefaultAsync(cancellationToken);
                return teacherView is null ? NotFound() : Ok(teacherView);
            }
            var result = await _mediator.Send(new GetStudentByIdQuery(id), cancellationToken);
            return Ok(result);

        }

    [HttpGet("{id:guid}/learning-history")]
    [HasPermission("Students", PermissionAction.View)]
    public async Task<IActionResult> GetLearningHistory(Guid id, CancellationToken cancellationToken)
    {
        if (!_currentUser.IsAuthenticated || !_currentBranch.HasBranch || _currentUser.UserBranchRoleId is null)
            return BadRequest(new { message = "ابتدا شعبه و نقش فعال را انتخاب کنید." });

        if (!await _ownershipGuard.CanAccessStudentAsync(id, User, cancellationToken)) return NotFound();

        var canView = await _permissionChecker.HasPermissionAsync(
            _currentUser.UserId,
            _currentBranch.BranchId,
            "Students",
            PermissionAction.View,
            cancellationToken,
            _currentUser.UserBranchRoleId);

        if (!canView)
            return Forbid();

        var student = await _context.Students
            .AsNoTracking()
            .Where(x => x.Id == id &&
                x.User.UserBranches.Any(branch =>
                    branch.BranchId == _currentBranch.BranchId && branch.IsActive))
            .Select(x => new
            {
                x.Id,
                x.StudentCode,
                x.User.FirstName,
                x.User.LastName
            })
            .FirstOrDefaultAsync(cancellationToken);

        if (student is null)
            return NotFound(new { message = "هنرجو در شعبه فعال پیدا نشد." });

        var activeRoleName = await _context.UserBranchRoles
            .AsNoTracking()
            .Where(x => x.Id == _currentUser.UserBranchRoleId.Value &&
                x.IsActive &&
                x.UserBranch.UserId == _currentUser.UserId &&
                x.UserBranch.BranchId == _currentBranch.BranchId &&
                x.UserBranch.IsActive &&
                x.Role.IsActive)
            .Select(x => x.Role.Name)
            .FirstOrDefaultAsync(cancellationToken);

        Guid? teacherId = null;
        if (string.Equals(activeRoleName, "Teacher", StringComparison.OrdinalIgnoreCase))
        {
            teacherId = await _context.Teachers
                .AsNoTracking()
                .Where(x => x.UserId == _currentUser.UserId)
                .Select(x => (Guid?)x.Id)
                .FirstOrDefaultAsync(cancellationToken);

            if (!teacherId.HasValue)
                return Forbid();
        }

        var assignmentsQuery = _context.LessonAssignments
            .AsNoTracking()
            .Where(x => x.StudentId == id &&
                x.Student.User.UserBranches.Any(branch =>
                    branch.BranchId == _currentBranch.BranchId && branch.IsActive));

        if (teacherId.HasValue)
            assignmentsQuery = assignmentsQuery.Where(x => x.TeacherId == teacherId.Value);

        var assignments = await assignmentsQuery
            .Include(x => x.Book)
            .Include(x => x.Instrument)
            .Include(x => x.Teacher).ThenInclude(x => x.User)
            .Include(x => x.LessonSessions).ThenInclude(x => x.Attendance)
            .Include(x => x.LessonSessions).ThenInclude(x => x.Evaluation)
            .Include(x => x.LessonSessions).ThenInclude(x => x.LessonContents).ThenInclude(x => x.BookItem)
            .Include(x => x.LessonSessions).ThenInclude(x => x.PracticeAssignments).ThenInclude(x => x.BookItem)
            .OrderByDescending(x => x.StartDate)
            .ToListAsync(cancellationToken);

        var assignmentDtos = assignments.Select(assignment => new
        {
            assignment.Id,
            assignment.StartDate,
            assignment.EndDate,
            Status = (int)assignment.Status,
            PaymentPlan = (int)assignment.PaymentPlan,
            assignment.SessionFee,
            BookTitle = assignment.Book.Title,
            InstrumentName = assignment.Instrument.Name,
            TeacherName = assignment.Teacher.User.FullName,
            Sessions = assignment.LessonSessions
                .OrderByDescending(session => session.SessionDate)
                .Select(session => new
                {
                    session.Id,
                    session.SessionDate,
                    session.StartTime,
                    session.EndTime,
                    session.DurationMinutes,
                    Status = (int)session.Status,
                    session.TeacherNote,
                    Attendance = session.Attendance == null ? null : new
                    {
                        Status = (int)session.Attendance.Status,
                        session.Attendance.CheckInAt,
                        session.Attendance.CheckOutAt,
                        session.Attendance.Reason,
                        session.Attendance.Note
                    },
                    Contents = session.LessonContents.Select(content => new
                    {
                        content.Id,
                        Title = content.BookItem.Title,
                        Type = (int)content.Type,
                        content.FromReference,
                        content.ToReference,
                        content.TeacherNote
                    }).ToList(),
                    PracticeAssignments = session.PracticeAssignments.Select(practice => new
                    {
                        practice.Id,
                        Title = practice.BookItem.Title,
                        practice.Instruction,
                        practice.DueDate,
                        Priority = (int)practice.Priority,
                        practice.FromReference,
                        practice.ToReference
                    }).ToList(),
                    Evaluation = session.Evaluation == null ? null : new
                    {
                        PracticeStatus = (int)session.Evaluation.PracticeStatus,
                        session.Evaluation.Score,
                        session.Evaluation.Strengths,
                        session.Evaluation.Weaknesses,
                        session.Evaluation.TeacherComment,
                        session.Evaluation.EvaluatedAt
                    }
                }).ToList()
        }).ToList();

        var allSessions = assignmentDtos.SelectMany(x => x.Sessions).ToList();
        var scoredEvaluations = allSessions
            .Where(x => x.Evaluation?.Score.HasValue == true)
            .Select(x => x.Evaluation!.Score!.Value)
            .ToList();

        return Ok(new
        {
            Student = student,
            Summary = new
            {
                AssignmentCount = assignmentDtos.Count,
                TotalSessions = allSessions.Count,
                CompletedSessions = allSessions.Count(x => x.Status == (int)LessonSessionStatus.Completed),
                PresentSessions = allSessions.Count(x => x.Attendance?.Status == (int)AttendanceStatus.Present),
                AbsentSessions = allSessions.Count(x => x.Attendance?.Status == (int)AttendanceStatus.Absent),
                LateSessions = allSessions.Count(x => x.Attendance?.Status == (int)AttendanceStatus.Late),
                TotalPractices = allSessions.Sum(x => x.PracticeAssignments.Count),
                CompletedPractices = allSessions.Sum(x => x.Evaluation?.PracticeStatus == (int)PracticeCompletionStatus.Completed ? 1 : 0),
                AverageScore = scoredEvaluations.Count == 0 ? (double?)null : Math.Round(scoredEvaluations.Average(), 1)
            },
            Assignments = assignmentDtos
        });
    }

    [HttpPatch("{id:guid}/activate")]
    [HasPermission("Students", PermissionAction.Manage)]
    public async Task<IActionResult> Activate(Guid id , CancellationToken cancellationToken)
    {
        if (await _ownershipGuard.IsTeacherContextAsync(User, cancellationToken) || await _ownershipGuard.IsSelfServiceContextAsync(User, cancellationToken)) return Forbid();
        if (!await _ownershipGuard.CanAccessStudentAsync(id, User, cancellationToken)) return NotFound();
        var result = await _mediator.Send(new ActivateStudentCommand(id), cancellationToken);
        return Ok(result);
    }

    [HttpPatch("{id:guid}/suspend")]
    [HasPermission("Students", PermissionAction.Manage)]
    public async Task<IActionResult> Suspend(Guid id, CancellationToken cancellationToken)
    {
        if (await _ownershipGuard.IsTeacherContextAsync(User, cancellationToken) || await _ownershipGuard.IsSelfServiceContextAsync(User, cancellationToken)) return Forbid();
        if (!await _ownershipGuard.CanAccessStudentAsync(id, User, cancellationToken)) return NotFound();
        var result = await _mediator.Send(new SuspendStudentCommand(id), cancellationToken);
        return Ok(result);
    }

    [HttpPatch("{id:guid}/block")]
    [HasPermission("Students", PermissionAction.Manage)]
    public async Task<IActionResult> Block(Guid id, CancellationToken cancellationToken)
    {
        if (await _ownershipGuard.IsTeacherContextAsync(User, cancellationToken) || await _ownershipGuard.IsSelfServiceContextAsync(User, cancellationToken)) return Forbid();
        if (!await _ownershipGuard.CanAccessStudentAsync(id, User, cancellationToken)) return NotFound();
        var result = await _mediator.Send(new BlockStudentCommand(id), cancellationToken);
        return Ok(result);
    }

    [HttpPatch("{id:guid}/unblock")]
    [HasPermission("Students", PermissionAction.Manage)]
    public async Task<IActionResult> Unblock(Guid id, CancellationToken cancellationToken)
    {
        if (await _ownershipGuard.IsTeacherContextAsync(User, cancellationToken) || await _ownershipGuard.IsSelfServiceContextAsync(User, cancellationToken)) return Forbid();
        if (!await _ownershipGuard.CanAccessStudentAsync(id, User, cancellationToken)) return NotFound();
        var result = await _mediator.Send(new UnblockStudentCommand(id), cancellationToken);
        return Ok(result);
    }

    [HttpPut("{id:guid}")]
    [HasPermission("Students", PermissionAction.Update)]
    public async Task<IActionResult> Update(Guid id,UpdateStudentCommand command, CancellationToken cancellationToken)
    {
        if (id != command.Id)
        {
            return BadRequest();
        }
        if (await _ownershipGuard.IsTeacherContextAsync(User, cancellationToken) || await _ownershipGuard.IsSelfServiceContextAsync(User, cancellationToken)) return Forbid();
        if (!await _ownershipGuard.CanAccessStudentAsync(id, User, cancellationToken)) return NotFound();
        var result =await _mediator.Send( command, cancellationToken);
        return Ok(result);
    }
}