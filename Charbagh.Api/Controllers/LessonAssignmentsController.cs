using MediatR;
using Charbagh.Infrastructure.Persistence.Context;
using Microsoft.EntityFrameworkCore;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Authorization;
using Charbagh.Application.LessonAssignments.Create;
using Charbagh.Application.LessonAssignments.GetAll;
using Charbagh.Application.LessonAssignments.GetById;
using Charbagh.Application.LessonAssignments.Complete;
using Charbagh.Application.LessonAssignments.Suspend;
using Charbagh.Application.LessonAssignments.Resume;
using Charbagh.Application.LessonAssignments.GetByStudentId;
using Charbagh.Application.LessonAssignments.Update;
using Charbagh.Application.Abstractions.Security;

namespace Charbagh.Api.Controllers;

[ApiController]
[Route("api/[controller]")]
public sealed class LessonAssignmentsController : ControllerBase
{
    private readonly IMediator _mediator;
    private readonly CharbaghDbContext _context;
    private readonly ICurrentUser _currentUser;

    public LessonAssignmentsController(IMediator mediator, CharbaghDbContext context, ICurrentUser currentUser)
    {
        _mediator = mediator;
        _context = context;
        _currentUser = currentUser;
    }

    [HttpPost]
    public async Task<IActionResult> Create(CreateLessonAssignmentCommand command, CancellationToken cancellationToken)
    {
        if (!command.EnrollmentRequestId.HasValue)
        {
            var standaloneResult = await _mediator.Send(command, cancellationToken);
            return CreatedAtAction(nameof(GetById), new { id = standaloneResult.Id }, standaloneResult);
        }

        await using var transaction = await _context.Database.BeginTransactionAsync(cancellationToken);
        var enrollmentRequest = await _context.EnrollmentRequests
            .FirstOrDefaultAsync(x => x.Id == command.EnrollmentRequestId.Value, cancellationToken);

        if (enrollmentRequest is null)
            return NotFound(new { message = "درخواست ثبت‌نام مرتبط پیدا نشد." });

        if (enrollmentRequest.Status != Charbagh.Domain.Enums.EnrollmentRequestStatus.Approved)
            return Conflict(new { message = "فقط درخواست‌های تأییدشده قابل تبدیل به تخصیص آموزشی هستند." });

        if (enrollmentRequest.LessonAssignmentId.HasValue)
            return Conflict(new { message = "برای این درخواست قبلاً تخصیص آموزشی ایجاد شده است." });

        if (enrollmentRequest.StudentId != command.StudentId || enrollmentRequest.InstrumentId != command.InstrumentId)
            return BadRequest(new { message = "هنرجو یا ساز تخصیص با درخواست ثبت‌نام مطابقت ندارد." });

        try
        {
            var result = await _mediator.Send(command, cancellationToken);
            enrollmentRequest.LinkLessonAssignment(result.Id);
            await _context.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return CreatedAtAction(nameof(GetById), new { id = result.Id }, result);
        }
        catch (InvalidOperationException exception)
        {
            await transaction.RollbackAsync(cancellationToken);
            return Conflict(new { message = exception.Message });
        }
    }

    [Authorize]
    [HttpGet("mine")]
    public async Task<IActionResult> GetMine(CancellationToken cancellationToken)
    {
        if (_currentUser.UserId == Guid.Empty)
            return Unauthorized();

        var assignments = await _context.LessonAssignments
            .AsNoTracking()
            .Where(x => x.Student.UserId == _currentUser.UserId)
            .OrderByDescending(x => x.StartDate)
            .Select(x => new
            {
                x.Id,
                x.StudentId,
                StudentName = x.Student.User.FirstName + " " + x.Student.User.LastName,
                x.BookId,
                BookTitle = x.Book.Title,
                x.TeacherId,
                TeacherName = x.Teacher.User.FirstName + " " + x.Teacher.User.LastName,
                x.InstrumentId,
                InstrumentName = x.Instrument.Name,
                x.StartDate,
                x.EndDate,
                x.SessionFee,
                PaymentPlan = (int)x.PaymentPlan,
                Status = (int)x.Status,
                Sessions = x.LessonSessions
                    .OrderBy(s => s.SessionDate)
                    .Select(s => new
                    {
                        s.Id,
                        s.SessionDate,
                        s.StartTime,
                        s.EndTime,
                        s.DurationMinutes,
                        Status = (int)s.Status,
                        AttendanceStatus = s.Attendance == null ? (int?)null : (int)s.Attendance.Status
                    }),
                TeachingPlans = x.TeachingPlans
                    .OrderBy(p => p.DisplayOrder)
                    .Select(p => new
                    {
                        p.Id,
                        p.DisplayOrder,
                        p.StartDate,
                        p.EndDate,
                        Status = (int)p.Status,
                        p.Objective,
                        BookTitle = p.Book.Title,
                        StartItemTitle = p.StartBookItem.Title,
                        TargetItemTitle = p.TargetBookItem == null ? null : p.TargetBookItem.Title
                    })
            })
            .ToListAsync(cancellationToken);

        return Ok(assignments);
    }

    [HttpGet]
    public async Task<IActionResult> GetAll ( CancellationToken cancellationToken)
    {
        var result =await _mediator.Send(new GetAllLessonAssignmentsQuery(), cancellationToken);

        return Ok(result);
    }

    [HttpGet("{id:guid}")]
    public async Task<IActionResult> GetById(Guid id , CancellationToken cancellationToken)
        {
            var result = await _mediator.Send(new GetLessonAssignmentByIdQuery(id), cancellationToken);
            return Ok(result);
        }

    [HttpGet("studentId/{id:guid}")]
    public async Task<IActionResult> GetByStudentId(Guid id, CancellationToken cancellationToken)
    {
        var result = await _mediator.Send(new GetLessonAssignmentByStudentIdQuery(id), cancellationToken);
        return Ok(result);
    }

    [HttpPatch("{id:guid}/complete")]
    public async Task<IActionResult> Complete(Guid id , DateOnly EndDate , CancellationToken cancellationToken)
    {
        var result = await _mediator.Send(new CompleteLessonAssignmentCommand(id , EndDate), cancellationToken);
        return Ok(result);
    }

    [HttpPatch("{id:guid}/suspend")]
    public async Task<IActionResult> Suspend(Guid id, CancellationToken cancellationToken)
    {
        var result = await _mediator.Send(new SuspendLessonAssignmentCommand(id), cancellationToken);
        return Ok(result);
    }

    [HttpPatch("{id:guid}/resume")]
    public async Task<IActionResult> Resume(Guid id, CancellationToken cancellationToken)
    {
        var result = await _mediator.Send(new ResumeLessonAssignmentCommand(id), cancellationToken);
        return Ok(result);
    }

    [HttpPut("{id:guid}")]
    public async Task<IActionResult> Update(Guid id,UpdateLessonAssignmentCommand command, CancellationToken cancellationToken)
    {
        if (id != command.Id)
        {
            return BadRequest();
        }
        var result =await _mediator.Send( command, cancellationToken);
        return Ok(result);
    }
}