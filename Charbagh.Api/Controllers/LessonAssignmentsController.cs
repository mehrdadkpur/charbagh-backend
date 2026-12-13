using MediatR;
using Charbagh.Infrastructure.Persistence.Context;
using Microsoft.EntityFrameworkCore;
using Microsoft.AspNetCore.Mvc;
using Charbagh.Application.LessonAssignments.Create;
using Charbagh.Application.LessonAssignments.GetAll;
using Charbagh.Application.LessonAssignments.GetById;
using Charbagh.Application.LessonAssignments.Complete;
using Charbagh.Application.LessonAssignments.Suspend;
using Charbagh.Application.LessonAssignments.Resume;
using Charbagh.Application.LessonAssignments.GetByStudentId;
using Charbagh.Application.LessonAssignments.Update;

namespace Charbagh.Api.Controllers;

[ApiController]
[Route("api/[controller]")]
public sealed class LessonAssignmentsController : ControllerBase
{
    private readonly IMediator _mediator;
    private readonly CharbaghDbContext _context;

    public LessonAssignmentsController(IMediator mediator, CharbaghDbContext context)
    {
        _mediator = mediator;
        _context = context;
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