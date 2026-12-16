using Charbagh.Api.Authorization;
using Charbagh.Domain.Enums;
using Microsoft.AspNetCore.Authorization;
using Charbagh.Application.Parents.Activate;
using Charbagh.Application.Parents.Block;
using Charbagh.Application.Parents.Create;
using Charbagh.Application.Parents.GetAll;
using Charbagh.Application.Parents.GetById;
using Charbagh.Application.Parents.Suspend;
using Charbagh.Application.Parents.Unblock;
using Charbagh.Application.Teachers.Activate;
using Charbagh.Application.Teachers.Block;
using Charbagh.Application.Teachers.Create;
using Charbagh.Application.Teachers.GetAll;
using Charbagh.Application.Teachers.GetById;
using Charbagh.Application.Teachers.Suspend;
using Charbagh.Application.Teachers.Unblock;
using Charbagh.Application.Teachers.Update;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Charbagh.Infrastructure.Persistence.Context;
using Charbagh.Application.Abstractions.Security;
using Microsoft.AspNetCore.Mvc;

namespace Charbagh.Api.Controllers;

[ApiController]
[Route("api/[controller]")]
[Authorize]
public sealed class ParentsController : ControllerBase
{
    private readonly IMediator _mediator;
    private readonly CharbaghDbContext _context;
    private readonly ICurrentUser _currentUser;

    public ParentsController(IMediator mediator, CharbaghDbContext context, ICurrentUser currentUser)
    {
        _mediator = mediator;
        _context = context;
        _currentUser = currentUser;
    }

    [HttpPost]
    [HasPermission("Parents", PermissionAction.Create)]
    public async Task<IActionResult> Create( CreateParentCommand command, CancellationToken cancellationToken)
    {
        var result = await _mediator.Send(command, cancellationToken);

        return CreatedAtAction( nameof(Application.Parents.GetById), new { id = result.Id }, result);
    }

    [HttpGet]
    [HasPermission("Parents", PermissionAction.View)]
    public async Task<IActionResult> GetAll ( CancellationToken cancellationToken)
    {
        var result =await _mediator.Send(new GetAllParentsQuery(), cancellationToken);

        return Ok(result);
    }

    [HttpGet("{id:guid}")]
    [HasPermission("Parents", PermissionAction.View)]
    public async Task<IActionResult> GetById(Guid id , CancellationToken cancellationToken)
        {
            var result = await _mediator.Send(new GetParentByIdQuery(id), cancellationToken);
            return Ok(result);

        }

    [HttpGet("mine/children")]
    public async Task<IActionResult> GetMyChildren(CancellationToken cancellationToken)
    {
        if (!_currentUser.IsAuthenticated || _currentUser.UserId == Guid.Empty)
            return Unauthorized();

        var parent = await _context.Parents
            .AsNoTracking()
            .Where(x => x.UserId == _currentUser.UserId && x.Status == ParentStatus.Active)
            .Select(x => new { x.Id, x.User.FirstName, x.User.LastName })
            .FirstOrDefaultAsync(cancellationToken);

        if (parent is null)
            return NotFound(new { message = "پرونده والد فعالی برای این حساب پیدا نشد." });

        var children = await _context.StudentParents
            .AsNoTracking()
            .Where(x => x.ParentId == parent.Id &&
                x.Student.User.Status == UserStatus.Active)
            .Select(x => new
            {
                StudentId = x.Student.Id,
                x.Student.StudentCode,
                x.Student.Status,
                FirstName = x.Student.User.FirstName,
                LastName = x.Student.User.LastName,
                Relationship = (int)x.Relationship,
                Assignments = x.Student.LessonAssignments
                    .OrderByDescending(a => a.StartDate)
                    .Select(a => new
                    {
                        a.Id,
                        a.StartDate,
                        a.EndDate,
                        Status = (int)a.Status,
                        InstrumentName = a.Instrument.Name,
                        BookTitle = a.Book.Title,
                        TeacherName = a.Teacher.User.FirstName + " " + a.Teacher.User.LastName,
                        Sessions = a.LessonSessions
                            .OrderBy(s => s.SessionDate)
                            .Select(s => new
                            {
                                s.Id,
                                s.SessionDate,
                                s.StartTime,
                                s.DurationMinutes,
                                Status = (int)s.Status,
                                AttendanceStatus = s.Attendance == null ? (int?)null : (int)s.Attendance.Status,
                                PracticeAssignments = s.PracticeAssignments.Select(p => new
                                {
                                    p.Id,
                                    Title = p.BookItem.Title,
                                    p.Instruction,
                                    p.DueDate,
                                    Priority = (int)p.Priority,
                                    SubmissionStatus = (int)p.SubmissionStatus,
                                    p.SubmittedAt,
                                    p.TeacherFeedback,
                                    p.ReviewedAt
                                }),
                                Evaluation = s.Evaluation == null ? null : new
                                {
                                    PracticeStatus = (int)s.Evaluation.PracticeStatus,
                                    s.Evaluation.Score,
                                    s.Evaluation.Strengths,
                                    s.Evaluation.Weaknesses,
                                    s.Evaluation.TeacherComment,
                                    s.Evaluation.EvaluatedAt
                                }
                            })
                    })
            })
            .ToListAsync(cancellationToken);

        return Ok(new
        {
            Parent = new { parent.Id, parent.FirstName, parent.LastName },
            Children = children
        });
    }

    [HttpPatch("{id:guid}/activate")]
    [HasPermission("Parents", PermissionAction.Manage)]
    public async Task<IActionResult> Activate(Guid id , CancellationToken cancellationToken)
    {
        var result = await _mediator.Send(new ActivateParentCommand(id), cancellationToken);
        return Ok(result);
    }

    [HttpPatch("{id:guid}/suspend")]
    [HasPermission("Parents", PermissionAction.Manage)]
    public async Task<IActionResult> Suspend(Guid id, CancellationToken cancellationToken)
    {
        var result = await _mediator.Send(new SuspendParentCommand(id), cancellationToken);
        return Ok(result);
    }

    [HttpPatch("{id:guid}/block")]
    [HasPermission("Parents", PermissionAction.Manage)]
    public async Task<IActionResult> Block(Guid id, CancellationToken cancellationToken)
    {
        var result = await _mediator.Send(new BlockParentCommand(id), cancellationToken);
        return Ok(result);
    }

    [HttpPatch("{id:guid}/unblock")]
    [HasPermission("Parents", PermissionAction.Manage)]
    public async Task<IActionResult> Unblock(Guid id, CancellationToken cancellationToken)
    {
        var result = await _mediator.Send(new UnblockParentCommand(id), cancellationToken);
        return Ok(result);
    }

}